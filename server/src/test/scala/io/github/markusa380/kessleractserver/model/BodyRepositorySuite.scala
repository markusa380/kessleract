package io.github.markusa380.kessleractserver.model

import cats.effect._
import com.dimafeng.testcontainers.PostgreSQLContainer
import com.dimafeng.testcontainers.munit._
import io.github.markusa380.kessleractserver.BodyFingerprint
import io.github.markusa380.kessleractserver.Database
import munit.CatsEffectSuite
import org.testcontainers.utility.DockerImageName

class BodyRepositorySuite extends CatsEffectSuite with TestContainerForEach {

  override val containerDef: PostgreSQLContainer.Def = PostgreSQLContainer.Def(
    dockerImageName = DockerImageName.parse("postgres:18"),
    databaseName = "test",
    username = "test",
    password = "test"
  )

  val kerbin   = BodyFingerprint("Kerbin", 600000, 3.5316e12, 670000, 84159300)
  val kerbin2x = BodyFingerprint("Kerbin", 1200000, 1.41264e13, 1340000, 168319000)

  test("bodies get IDs from 1000, and the same fingerprint the same ID") {
    withRepo { repo =>
      for {
        missing <- repo.find(kerbin)
        _ = assertEquals(missing, None)
        kerbinId <- repo.findOrCreate(kerbin)
        _ = assert(kerbinId >= 1000, s"Body ID should be at least 1000, was $kerbinId")
        again <- repo.findOrCreate(kerbin).replicateA(3)
        _ = assertEquals(again, List.fill(3)(kerbinId))
        kerbin2xId <- repo.findOrCreate(kerbin2x)
        _ = assertEquals(kerbin2xId, kerbinId + 1, "Finding an existing body should not use up an ID")
        found <- repo.find(kerbin2x)
        _ = assertEquals(found, Some(kerbin2xId))
      } yield ()
    }
  }

  def withRepo[A](test: BodyRepository => IO[A]): IO[A] =
    withContainers { container =>
      Database
        .transactorFor(container.jdbcUrl, container.username, container.password)
        .use(xa => test(new BodyRepository(xa)))
    }
}
