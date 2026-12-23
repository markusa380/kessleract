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
import scalapb_circe.codec._

class ServerSuite extends CatsEffectSuite with TestContainerForEach {

  override val containerDef: PostgreSQLContainer.Def = PostgreSQLContainer.Def(
    dockerImageName = DockerImageName.parse("postgres:18"),
    databaseName = "test",
    username = "test",
    password = "test"
  )

  val legacyBodyIndex = 1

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
    Request[IO](Method.POST, uri"/download").withEntity(
      Json.obj((Seq("body" -> Json.fromInt(legacyBodyIndex), "take" -> Json.fromInt(take)) ++ situation): _*)
    )

  test("an oversized request is answered with 413") {
    withApp { (app, _) =>
      val oversized = Json.obj("allowableParts" -> Json.arr(Json.fromString("x" * (Server.maxRequestBytes + 1))))
      app.run(Request[IO](Method.POST, uri"/download").withEntity(oversized)).map(response => assertEquals(response.status, Status.PayloadTooLarge))
    }
  }

  test("downloads are capped at maxDownloadTake and a negative take returns nothing") {
    withApp { (app, vesselRepo) =>
      for {
        _         <- (1 to maxDownloadTake + 1).toList.traverse_(i => vesselRepo.upsertVessel(legacyBodyIndex, vessel(i)))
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
    withApp { (app, vesselRepo) =>
      val vessels = (request: Request[IO]) => app.run(request).flatMap(_.as[DownloadResponse]).map(_.vessels.flatMap(_.vessel).toList)
      for {
        _           <- vesselRepo.upsertVessel(legacyBodyIndex, landedVessel)
        _           <- vesselRepo.upsertVessel(legacyBodyIndex, vessel(2))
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

  def withApp[A](test: (HttpApp[IO], VesselRepository) => IO[A]): IO[A] =
    withContainers { container =>
      Database
        .transactorFor(container.jdbcUrl, container.username, container.password)
        .use { xa =>
          val vesselRepo = VesselRepository(xa)
          test(Server.httpApp(vesselRepo, BodyRepository(xa)), vesselRepo)
        }
    }
}
