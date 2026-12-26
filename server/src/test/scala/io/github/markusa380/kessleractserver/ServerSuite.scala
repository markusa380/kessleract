package io.github.markusa380.kessleractserver

import cats.effect._
import cats.syntax.all._
import com.dimafeng.testcontainers.PostgreSQLContainer
import com.dimafeng.testcontainers.munit._
import io.circe.Json
import io.github.markusa380.kessleractserver.model._
import kessleract.pb.messages._
import kessleract.pb.service.DownloadResponse
import munit.CatsEffectSuite
import org.http4s._
import org.http4s.circe.CirceEntityDecoder._
import org.http4s.circe.CirceEntityEncoder._
import org.http4s.implicits._
import org.testcontainers.utility.DockerImageName
import org.typelevel.ci.CIStringSyntax
import scalapb_circe.codec._

class ServerSuite extends CatsEffectSuite with TestContainerForEach {

  override val containerDef: PostgreSQLContainer.Def = PostgreSQLContainer.Def(
    dockerImageName = DockerImageName.parse("postgres:18"),
    databaseName = "test",
    username = "test",
    password = "test"
  )

  val kerbin = BodySpec("Kerbin", 600000, 3.5316e12, 670000, 84159300)

  def vessel(i: Int): VesselSpec = VesselSpec(
    partSpecs = (1 to 3).map(p =>
      PartSpec(
        name = s"part$p-$i",
        position = Some(Vector3()),
        rotation = Some(Quaternion(w = 1.0f))
      )
    )
  )

  def download(take: Int, situation: (String, Json)*): Request[IO] =
    Request[IO](Method.POST, uri"/download")
      .withEntity(
        Json.obj((Seq("bodySpec" -> scalapb_circe.JsonFormat.toJson(kerbin), "take" -> Json.fromInt(take)) ++ situation): _*)
      )
      .putHeaders("Kessleract-Version" -> "0.0.12")

  test("an oversized request is answered with 413") {
    withApp { (app, _, _) =>
      val oversized = Json.obj("allowableParts" -> Json.arr(Json.fromString("x" * (Server.maxRequestBytes + 1))))
      app.run(Request[IO](Method.POST, uri"/download").withEntity(oversized)).map(response => assertEquals(response.status, Status.PayloadTooLarge))
    }
  }

  test("downloads are capped at maxDownloadTake and a negative take returns nothing") {
    withApp { (app, vesselRepo, bodyRepo) =>
      for {
        bodyId    <- bodyRepo.findOrCreate(BodyFingerprint.of(kerbin))
        _         <- (1 to maxDownloadTake + 1).toList.traverse_(i => vesselRepo.upsertVessel(bodyId, vessel(i)))
        tooMany   <- app.run(download(1000)).flatMap(_.as[DownloadResponse])
        negative  <- app.run(download(-1))
        noVessels <- negative.as[DownloadResponse]
      } yield {
        assertEquals(tooMany.vessels.size, maxDownloadTake)
        assertEquals(negative.status, Status.Ok)
        assert(noVessels.vessels.isEmpty)
      }
    }
  }

  test("a download returns landed vessels only if it asks for them, and orbiting ones by default") {
    val landedVessel = vessel(1).copy(location = VesselSpec.Location.LandedSpec(LandedSpec(terrainDetail = Some(TerrainDetail(1, 10)))))
    withApp { (app, vesselRepo, bodyRepo) =>
      val vessels = (request: Request[IO]) => app.run(request).flatMap(_.as[DownloadResponse]).map(_.vessels.flatMap(_.vessel).toList)
      for {
        bodyId      <- bodyRepo.findOrCreate(BodyFingerprint.of(kerbin))
        _           <- vesselRepo.upsertVessel(bodyId, landedVessel)
        _           <- vesselRepo.upsertVessel(bodyId, vessel(2))
        unspecified <- vessels(download(10))
        orbiting    <- vessels(download(10, "orbiting" -> Json.obj()))
        landed      <- vessels(download(10, "landed" -> Json.obj("terrainDetail" -> Json.obj("minSubdivision" -> Json.fromInt(1), "maxSubdivision" -> Json.fromInt(10)))))
        otherDetail <- vessels(download(10, "landed" -> Json.obj("terrainDetail" -> Json.obj("minSubdivision" -> Json.fromInt(1), "maxSubdivision" -> Json.fromInt(9)))))
        noDetail    <- vessels(download(10, "landed" -> Json.obj()))
      } yield {
        assertEquals(unspecified, List(vessel(2)))
        assertEquals(orbiting, List(vessel(2)))
        assertEquals(landed, List(landedVessel))
        assertEquals(otherDetail, List.empty)
        assertEquals(noDetail, List.empty)
      }
    }
  }

  test("requests of old clients without a body spec are rejected") {
    withApp { (app, _, _) =>
      List(uri"/download", uri"/upload", uri"/vesselinfo").traverse_ { uri =>
        val request = Json.obj("body" -> Json.fromInt(1), "take" -> Json.fromInt(1), "vessel" -> scalapb_circe.JsonFormat.toJson(vessel(1)))
        app.run(Request[IO](Method.POST, uri).withEntity(request)).map(response => assertEquals(response.status, Status.BadRequest))
      }
    }
  }

  test("a vote that still contains a body spec counts, and a vote for an unknown vessel is rejected") {
    val vote = (hash: Int) => Request[IO](Method.POST, uri"/vote").withEntity(Json.obj("bodySpec" -> scalapb_circe.JsonFormat.toJson(kerbin), "vesselHash" -> Json.fromInt(hash), "upvote" -> Json.True))
    withApp { (app, vesselRepo, bodyRepo) =>
      for {
        bodyId  <- bodyRepo.findOrCreate(BodyFingerprint.of(kerbin))
        _       <- vesselRepo.upsertVessel(bodyId, vessel(1))
        known   <- app.run(vote(vesselHash(vessel(1))))
        unknown <- app.run(vote(vesselHash(vessel(2))))
        tally   <- vesselRepo.getTally(bodyId, vessel(1))
      } yield {
        assertEquals(known.status, Status.Ok)
        assertEquals(unknown.status, Status.BadRequest)
        assertEquals(tally, 1)
      }
    }
  }

  test("a download names the requested body and the one each vessel was uploaded from, and never returns landed vessels of resized bodies") {
    val scaledKerbin = BodyFingerprint("Kerbin", 1500000, 2.20725e13, 1573500, 210398000)
    val landedVessel = vessel(1).copy(location = VesselSpec.Location.LandedSpec(LandedSpec(terrainDetail = Some(TerrainDetail(1, 10)))))
    val lenient      = "orbiting" -> Json.obj("lenient" -> Json.True)
    withApp { (app, vesselRepo, bodyRepo) =>
      val response = (request: Request[IO]) => app.run(request).flatMap(_.as[DownloadResponse])
      for {
        scaledId <- bodyRepo.findOrCreate(scaledKerbin)
        _        <- vesselRepo.upsertVessel(scaledId, vessel(2))
        _        <- vesselRepo.upsertVessel(scaledId, landedVessel)
        exact    <- response(download(10))
        resized  <- response(download(10, lenient))
        kerbinId <- bodyRepo.findOrCreate(BodyFingerprint.of(kerbin))
        _        <- vesselRepo.upsertVessel(kerbinId, vessel(3))
        both     <- response(download(10, lenient))
      } yield {
        assertEquals(exact, DownloadResponse())
        assertEquals(resized.body, None)
        assertEquals(resized.vessels.toList.map(v => (v.body, v.bodySpec)), List((scaledId, Some(scaledKerbin.toSpec))))
        assertEquals(both.body, Some(kerbinId))
        assertEquals(both.vessels.toList.map(v => (v.body, v.bodySpec)), List((kerbinId, Some(BodyFingerprint.of(kerbin).toSpec)), (scaledId, Some(scaledKerbin.toSpec))))
      }
    }
  }

  test("landed vessels are only returned for the exact body") {
    val terrainDetail = TerrainDetail(1, 10)
    val landedVessel  = vessel(1).copy(location = VesselSpec.Location.LandedSpec(LandedSpec(terrainDetail = Some(terrainDetail))))
    val landed        = "landed" -> Json.obj("terrainDetail" -> scalapb_circe.JsonFormat.toJson(terrainDetail))
    withApp { (app, vesselRepo, bodyRepo) =>
      val response = app.run(download(10, landed)).flatMap(_.as[DownloadResponse])
      for {
        scaledId  <- bodyRepo.findOrCreate(BodyFingerprint("Kerbin", 1500000, 2.20725e13, 1573500, 210398000))
        _         <- vesselRepo.upsertVessel(scaledId, landedVessel)
        otherBody <- response
        kerbinId  <- bodyRepo.findOrCreate(BodyFingerprint.of(kerbin))
        _         <- vesselRepo.upsertVessel(kerbinId, landedVessel)
        exactBody <- response
      } yield {
        assertEquals(otherBody.vessels.toList, List.empty)
        assertEquals(exactBody.vessels.toList.map(_.body), List(kerbinId))
      }
    }
  }

  test("clients that send no version get no fields that they do not know") {
    withApp { (app, vesselRepo, bodyRepo) =>
      for {
        bodyId   <- bodyRepo.findOrCreate(BodyFingerprint.of(kerbin))
        _        <- vesselRepo.upsertVessel(bodyId, vessel(1))
        response <- app.run(download(1).removeHeader(ci"Kessleract-Version")).flatMap(_.as[Json])
      } yield {
        assertEquals(response.hcursor.keys.map(_.toSet), Some(Set("vessels")))
        assertEquals(response.hcursor.downField("vessels").downArray.keys.map(_.toSet), Some(Set("vessel", "hash")))
      }
    }
  }

  def withApp[A](test: (HttpApp[IO], VesselRepository, BodyRepository) => IO[A]): IO[A] =
    withContainers { container =>
      Database
        .transactorFor(container.jdbcUrl, container.username, container.password)
        .use { xa =>
          val vesselRepo = VesselRepository(xa)
          val bodyRepo   = BodyRepository(xa)
          test(Server.httpApp(vesselRepo, bodyRepo), vesselRepo, bodyRepo)
        }
    }
}
