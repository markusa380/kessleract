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

  def download(take: Int): Request[IO] =
    Request[IO](Method.POST, uri"/download").withEntity(Json.obj("body" -> Json.fromInt(legacyBodyIndex), "take" -> Json.fromInt(take)))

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
