package io.github.markusa380.kessleractserver

import cats.effect.IO
import cats.syntax.all._
import com.comcast.ip4s._
import io.github.markusa380.kessleractserver.model._
import org.http4s.HttpApp
import org.http4s.ember.client.EmberClientBuilder
import org.http4s.ember.server.EmberServerBuilder
import org.http4s.implicits._
import org.http4s.server.middleware.EntityLimiter

object Server:

  val maxRequestBytes = 256 * 1024

  lazy val port = sys.env.get("PORT").getOrElse("8080").toInt

  def httpApp(vesselRepo: VesselRepository, bodyRepo: BodyRepository): HttpApp[IO] =
    EntityLimiter(
      Vessels(vesselRepo, bodyRepo).routes
        .<+>(HtmlReport(vesselRepo).routes)
        .orNotFound,
      maxRequestBytes
    )

  def run: IO[Nothing] =
    (for {
      client <- EmberClientBuilder.default[IO].build
      tx     <- Database.transactor
      vesselDatabase = VesselRepository(tx)
      bodyDatabase   = BodyRepository(tx)
      _ <-
        EmberServerBuilder
          .default[IO]
          .withHost(ipv4"0.0.0.0")
          .withPort(Port.fromInt(port).get)
          .withHttpApp(httpApp(vesselDatabase, bodyDatabase))
          .build
    } yield ()).useForever
