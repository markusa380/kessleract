package io.github.markusa380.kessleractserver.model

import cats.effect._
import cats.syntax.all._
import com.dimafeng.testcontainers.PostgreSQLContainer
import com.dimafeng.testcontainers.munit._
import doobie.util.ExecutionContexts
import io.github.markusa380.kessleractserver.BodyFingerprint
import io.github.markusa380.kessleractserver.Database
import io.github.markusa380.kessleractserver.vesselHash
import kessleract.pb.messages._
import munit.CatsEffectSuite
import org.testcontainers.utility.DockerImageName

class VesselRepositorySuite extends CatsEffectSuite with TestContainerForEach {

  override val containerDef: PostgreSQLContainer.Def = PostgreSQLContainer.Def(
    dockerImageName = DockerImageName.parse("postgres:18"),
    databaseName = "test",
    username = "test",
    password = "test"
  )

  test("scenario based") {
    withRepo { (repo, bodyRepo) =>
      for {
        bodyId  <- bodyRepo.findOrCreate(kerbin)
        dunaId  <- bodyRepo.findOrCreate(duna)
        exists1 <- repo.alreadyExists(bodyId, testVessel)
        _ = assert(!exists1, "Vessel should not exist yet")
        _       <- repo.upsertVessel(bodyId, testVessel)
        exists2 <- repo.alreadyExists(bodyId, testVessel)
        _    = assert(exists2, "Vessel should exist")
        hash = vesselHash(testVessel)
        r1 <- repo.drawTuples(
          kerbin,
          excludedHashes = Seq.empty,
          take = 10,
          allowablePartsOpt = None,
          landedOn = None
        )
        _ = assert(
          r1 == List((hash, testVessel, 0)),
          "Should return the inserted vessel"
        )
        r2 <- repo.drawTuples(
          kerbin,
          excludedHashes = Seq(hash),
          take = 1,
          allowablePartsOpt = None,
          landedOn = None
        )
        _ = assert(r2.isEmpty, "Should not return the excluded vessel")
        r3 <- repo.drawTuples(
          kerbin,
          excludedHashes = Seq.empty,
          take = 10,
          allowablePartsOpt = Some(Seq("part1", "part2", "part3", "part4")),
          landedOn = None
        )
        _ = assert(
          r3 == List((hash, testVessel, 0)),
          "Should return the vessel with allowable parts"
        )
        r4 <- repo.drawTuples(
          kerbin,
          excludedHashes = Seq.empty,
          take = 10,
          allowablePartsOpt = Some(Seq("part1", "part2")),
          landedOn = None
        )
        _ = assert(
          r4.isEmpty,
          "Should not return the vessel when request is missing allowable parts"
        )

        _ <- repo.upsertVote("ip1", hash, Some(bodyId), 1)
        _ <- repo.upsertVote("ip2", hash, Some(bodyId), 1)
        _ <- repo.upsertVote("ip2", hash, Some(bodyId), 1)
        _ <- repo.upsertVote("ip3", hash, Some(bodyId), -1)

        tally <- repo.getTally(bodyId, testVessel)
        _ = assert(tally == 1, "Vote tally should be 1")

        upDownVotes <- repo.getVoteCounts
        _ = assert(
          upDownVotes == (2, 1),
          "Upvote count should be 2 and downvote count should be 1"
        )

        r5 <- repo.drawTuples(
          kerbin,
          excludedHashes = Seq.empty,
          take = 10,
          allowablePartsOpt = None,
          landedOn = None
        )
        _ = assert(
          r5 == List((hash, testVessel, 1)),
          "Should return the vessel with correct vote tally"
        )

        vesselSlightlyModified = testVessel.copy(
          partSpecs = testVessel.partSpecs.map(spec => spec.copy(position = spec.position.map(p => p.copy(x = p.x + 0.1f)))),
          location = VesselSpec.Location.OrbitSpec(testOrbit.copy(semiMajorAxis = 20000.0))
        )

        _ <- repo.upsertVessel(bodyId, vesselSlightlyModified)
        r6 <- repo.drawTuples(
          kerbin,
          excludedHashes = Seq.empty,
          take = 10,
          allowablePartsOpt = None,
          landedOn = None
        )
        _ = assert(
          r6 == List((hash, vesselSlightlyModified, 1)),
          "Should return the updated vessel"
        )

        _     <- repo.upsertVessel(dunaId, testVessel)
        count <- repo.getVesselCount
        _ = assert(count == 2, "There should be 2 vessels in total")

        r7 <- repo.drawTuples(
          duna,
          excludedHashes = Seq.empty,
          take = 10,
          allowablePartsOpt = None,
          landedOn = None
        )
        _ = assert(
          r7 == List((hash, testVessel, 0)),
          "Should return the vessel for the other body"
        )

        vesselWithNewPart = testVessel.copy(
          partSpecs = testVessel.partSpecs :+ PartSpec(
            name = "part4",
            parentIndex = 0,
            position = Some(Vector3(x = 0.0f, y = 0.0f, z = 1.0f)),
            rotation = Some(Quaternion(x = 0.0f, y = 0.0f, z = 0.0f, w = 1.0f)),
            attachments = Seq(),
            surfaceAttachment = None
          )
        )
        vesselWithNewPartHash = vesselHash(vesselWithNewPart)

        _ <- repo.upsertVessel(bodyId, vesselWithNewPart)
        r8 <- repo.drawTuples(
          kerbin,
          excludedHashes = Seq.empty,
          take = 10,
          allowablePartsOpt = None,
          landedOn = None
        )
        _ = assert(
          r8.sortBy(_._1) == List(
            (vesselWithNewPartHash, vesselWithNewPart, 0),
            (hash, vesselSlightlyModified, 1)
          ).sortBy(_._1),
          "Should return both vessels"
        )
      } yield ()
    }
  }

  test("vessels without votes are still drawn, but less often than upvoted ones") {
    val unvotedVessel  = testVessel.copy(partSpecs = testVessel.partSpecs.take(2))
    val upvotedHash    = vesselHash(testVessel)
    val unvotedHash    = vesselHash(unvotedVessel)
    val drawSingleHash = (repo: VesselRepository) => repo.drawTuples(kerbin, excludedHashes = Seq.empty, take = 1, allowablePartsOpt = None, landedOn = None).map(_.map(_._1))
    withRepo { (repo, bodyRepo) =>
      for {
        bodyId <- bodyRepo.findOrCreate(kerbin)
        _      <- repo.upsertVessel(bodyId, testVessel)
        _      <- repo.upsertVessel(bodyId, unvotedVessel)
        _      <- (1 to 9).toList.traverse_(i => repo.upsertVote(s"ip$i", upvotedHash, Some(bodyId), 1))
        draws  <- drawSingleHash(repo).replicateA(200).map(_.flatten)
        counts = draws.groupMapReduce(identity)(_ => 1)(_ + _)
        _      = assert(counts.getOrElse(unvotedHash, 0) > 0, s"Unvoted vessel should be drawn sometimes: $counts")
        _      = assert(counts.getOrElse(upvotedHash, 0) > counts.getOrElse(unvotedHash, 0), s"Upvoted vessel should be drawn more often: $counts")
      } yield ()
    }
  }

  test("orbiting and landed vessels are requested separately") {
    val detail       = TerrainDetail(minSubdivision = 1, maxSubdivision = 10)
    val landedVessel = testVessel.copy(location = VesselSpec.Location.LandedSpec(LandedSpec(latitude = 1.0, longitude = 2.0, terrainDetail = Some(detail))))
    val find         = (repo: VesselRepository, landedOn: Option[TerrainDetail]) => repo.drawTuples(kerbin, excludedHashes = Seq.empty, take = 10, allowablePartsOpt = None, landedOn = landedOn).map(_.map(_._2))
    withRepo { (repo, bodyRepo) =>
      for {
        bodyId             <- bodyRepo.findOrCreate(kerbin)
        _                  <- repo.upsertVessel(bodyId, testVessel)
        orbiting           <- find(repo, None)
        landed             <- find(repo, Some(detail))
        _                  <- repo.upsertVessel(bodyId, landedVessel)
        orbitingAfterwards <- find(repo, None)
        landedAfterwards   <- find(repo, Some(detail))
      } yield {
        assertEquals(orbiting, List(testVessel))
        assertEquals(landed, List.empty)
        assertEquals(orbitingAfterwards, List.empty)
        assertEquals(landedAfterwards, List(landedVessel))
      }
    }
  }

  test("only vessels with at least one of the required parts are returned") {
    val find = (repo: VesselRepository, requiredAnyParts: Seq[String]) => repo.drawTuples(kerbin, excludedHashes = Seq.empty, take = 10, allowablePartsOpt = None, landedOn = None, requiredAnyParts = requiredAnyParts).map(_.map(_._2))
    withRepo { (repo, bodyRepo) =>
      for {
        bodyId       <- bodyRepo.findOrCreate(kerbin)
        _            <- repo.upsertVessel(bodyId, testVessel)
        noneRequired <- find(repo, Seq.empty)
        oneIncluded  <- find(repo, Seq("part2", "part4"))
        noneIncluded <- find(repo, Seq("part4"))
      } yield {
        assertEquals(noneRequired, List(testVessel))
        assertEquals(oneIncluded, List(testVessel))
        assertEquals(noneIncluded, List.empty)
      }
    }
  }

  test("vessels of resized bodies only fill up what the exact body leaves open") {
    val kerbinVessel = testVessel
    val scaledVessel = testVessel.copy(partSpecs = testVessel.partSpecs.take(2))
    val dunaVessel   = testVessel.copy(partSpecs = testVessel.partSpecs.take(1))
    val drawBodies   = (repo: VesselRepository, take: Int, lenient: Boolean) => repo.draw(kerbin, excludedHashes = Seq.empty, take = take, allowablePartsOpt = None, landedOn = None, lenient = lenient).map(_.map(_.body))
    withRepo { (repo, bodyRepo) =>
      for {
        scaledId  <- bodyRepo.findOrCreate(scaledKerbin)
        dunaId    <- bodyRepo.findOrCreate(duna)
        _         <- repo.upsertVessel(scaledId, scaledVessel)
        _         <- repo.upsertVessel(dunaId, dunaVessel)
        unknown   <- drawBodies(repo, 10, true)
        kerbinId  <- bodyRepo.findOrCreate(kerbin)
        _         <- repo.upsertVessel(kerbinId, kerbinVessel)
        _         <- (1 to 9).toList.traverse_(i => repo.upsertVote(s"ip$i", vesselHash(scaledVessel), Some(scaledId), 1))
        single    <- drawBodies(repo, 1, true).replicateA(20)
        all       <- drawBodies(repo, 10, true)
        exactOnly <- drawBodies(repo, 10, false)
      } yield {
        assertEquals(unknown, List(scaledKerbin))
        assertEquals(single.flatten.distinct, List(kerbin))
        assertEquals(all, List(kerbin, scaledKerbin))
        assertEquals(exactOnly, List(kerbin))
      }
    }
  }

  test("a vote without a body applies to all vessels with the hash, and an unknown vessel gets none") {
    val hash = vesselHash(testVessel)
    withRepo { (repo, bodyRepo) =>
      for {
        kerbinId    <- bodyRepo.findOrCreate(kerbin)
        dunaId      <- bodyRepo.findOrCreate(duna)
        _           <- repo.upsertVessel(kerbinId, testVessel)
        _           <- repo.upsertVessel(dunaId, testVessel)
        single      <- repo.upsertVote("ip1", hash, Some(kerbinId), 1)
        both        <- repo.upsertVote("ip2", hash, None, 1)
        unknown     <- repo.upsertVote("ip3", hash + 1, None, 1)
        unknownBody <- repo.upsertVote("ip3", hash, Some(dunaId + 1), 1)
        kerbinTally <- repo.getTally(kerbinId, testVessel)
        dunaTally   <- repo.getTally(dunaId, testVessel)
      } yield {
        assertEquals((single, both, unknown, unknownBody), (1, 2, 0, 0))
        assertEquals((kerbinTally, dunaTally), (2, 1))
      }
    }
  }

  val kerbin       = BodyFingerprint("Kerbin", 600000, 3.5316e12, 670000, 84159300)
  val scaledKerbin = BodyFingerprint("Kerbin", 1500000, 2.20725e13, 1573500, 210398000)
  val duna         = BodyFingerprint("Duna", 320000, 3.01363e11, 370000, 47921900)

  extension (repo: VesselRepository)
    def drawTuples(
        body: BodyFingerprint,
        excludedHashes: Seq[Int],
        take: Int,
        allowablePartsOpt: Option[Seq[String]],
        landedOn: Option[TerrainDetail],
        requiredAnyParts: Seq[String] = Seq.empty
    ): IO[List[(Int, VesselSpec, Int)]] =
      repo.draw(body, excludedHashes, take, allowablePartsOpt, landedOn, requiredAnyParts).map(_.map(drawn => (drawn.hash, drawn.vessel, drawn.tally)))

  val testOrbit = OrbitSpec(
    semiMajorAxis = 10000.0,
    eccentricity = 0.1,
    inclination = 45.0,
    argumentOfPeriapsis = 120.0,
    longitudeOfAscendingNode = 80.0,
    meanAnomalyAtEpoch = 30.0,
    epoch = 123456.0
  )

  val testVessel = VesselSpec(
    location = VesselSpec.Location.OrbitSpec(testOrbit),
    partSpecs = Seq(
      PartSpec(
        name = "part1",
        parentIndex = 0,
        position = Some(Vector3(x = 0.0f, y = 0.0f, z = 0.0f)),
        rotation = Some(Quaternion(x = 0.0f, y = 0.0f, z = 0.0f, w = 1.0f)),
        attachments = Seq("node_stack_top,0", "node_stack_bottom,1"),
        surfaceAttachment = Some("srfAttach,2"),
        moduleVariantName = Some("variantA")
      ),
      PartSpec(
        name = "part2",
        parentIndex = 0,
        position = Some(Vector3(x = 1.0f, y = 0.0f, z = 0.0f)),
        rotation = Some(Quaternion(x = 0.0f, y = 0.0f, z = 0.0f, w = 1.0f)),
        attachments = Seq("node_stack_top,0"),
        surfaceAttachment = None,
        moduleVariantName = None
      ),
      PartSpec(
        name = "part3",
        parentIndex = 1,
        position = Some(Vector3(x = 0.0f, y = 1.0f, z = 0.0f)),
        rotation = Some(Quaternion(x = 0.0f, y = 0.0f, z = 0.0f, w = 1.0f)),
        attachments = Seq(),
        surfaceAttachment = None,
        moduleVariantName = Some("")
      )
    )
  )

  def withRepo[A](test: (VesselRepository, BodyRepository) => IO[A]): IO[A] =
    withContainers { container =>
      val deps = for {
        ce <- ExecutionContexts.fixedThreadPool[IO](2)
        xa <- Database.transactorFor(
          container.jdbcUrl,
          container.username,
          container.password
        )
      } yield (new VesselRepository(xa), new BodyRepository(xa))

      deps.use { case (repo, bodyRepo) =>
        test(repo, bodyRepo)
      }
    }
}
