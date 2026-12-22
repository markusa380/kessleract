package io.github.markusa380.kessleractserver

import cats.effect._
import io.github.markusa380.kessleractserver.model.VesselRepository
import org.http4s._
import org.http4s.dsl.io._
import org.typelevel.ci.CIStringSyntax
import scalatags.Text.all._
import scalatags.Text.tags2

import scala.io.Source

case class HtmlReport(vesselRepo: VesselRepository) {

  val routes: HttpRoutes[IO] =
    HttpRoutes.of[IO] { case GET -> Root =>
      for {
        html <- htmlReport
        resp <- Ok(html, Headers(Header.Raw(ci"Content-Type", "text/html; charset=UTF-8")))
      } yield resp
    }

  def htmlReport: IO[String] =
    for
      vesselCount <- vesselRepo.getVehicleCount
      votes       <- vesselRepo.getVoteCounts
    yield render(vesselCount, votes._1, votes._2)

  def render(vesselCount: Int, upvotes: Int, downvotes: Int): String =
    page(
      h1("Kessleract"),
      div(cls := "tiles")(
        statTile("Vessels", vesselCount),
        statTile("Upvotes", upvotes),
        statTile("Downvotes", downvotes)
      ),
      tags2.nav(
        a(href := "https://spacedock.info/mod/4016/Kessleract")("SpaceDock"),
        a(href := "https://forum.kerbalspaceprogram.com/topic/229073-1125-kessleract-discover-abandoned-vessels/")(
          "Forum"
        ),
        a(href := "https://github.com/markusa380/kessleract")("GitHub")
      )
    )

  private def page(content: Modifier*): String =
    "<!DOCTYPE html>" + html(attr("lang") := "en")(
      head(
        meta(charset := "UTF-8"),
        meta(name    := "viewport", attr("content") := "width=device-width, initial-scale=1"),
        tags2.title("Kessleract Report"),
        tags2.style(raw(css))
      ),
      body(tags2.main(content))
    ).render

  private def statTile(label: String, value: Int): Frag =
    div(cls := "tile")(
      div(cls := "value")(value.toString),
      div(cls := "label")(label)
    )

  private val css = Source.fromResource("report.css").mkString
}
