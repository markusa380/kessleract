package io.github.markusa380.kessleractserver

import cats.data.EitherT
import cats.effect.IO
import cats.effect.std.Random
import cats.syntax.all._
import io.github.markusa380.kessleractserver.model._
import kessleract.pb.messages.BodySpec
import kessleract.pb.messages.TerrainDetail
import kessleract.pb.service._
import org.http4s._
import org.http4s.circe.CirceEntityDecoder._
import org.http4s.circe.CirceEntityEncoder._
import org.http4s.dsl.io._
import org.http4s.server.middleware.EntityLimiter
import org.typelevel.ci.CIStringSyntax
import scalapb_circe.codec._

val maxDownloadTake = 10

case class Vessels(vesselRepo: VesselRepository, bodyRepo: BodyRepository):

  def parseBody(spec: Option[BodySpec]): EitherT[IO, ValidationError, BodyFingerprint] =
    EitherT.fromEither(BodyFingerprint.parse(spec).left.map(ValidationError(_)))

  def vesselInfo(
      request: VesselInfoRequest
  ): EitherT[IO, ValidationError, VesselInfoResponse] = for {
    vessel <- EitherT.fromOption(
      request.vessel,
      ValidationError("Missing vessel spec")
    )
    body   <- parseBody(request.bodySpec)
    bodyId <- EitherT.liftF(bodyRepo.find(body))
    alreadyExists <- EitherT.liftF(
      bodyId.fold(IO.pure(false))(vesselRepo.alreadyExists(_, vessel))
    )
    tally <- EitherT.liftF(bodyId.fold(IO.pure(0))(vesselRepo.getTally(_, vessel)))
  } yield VesselInfoResponse(
    alreadyUploaded = alreadyExists,
    votes = tally,
    canUpload = validateVesselSpec(vessel).isRight
  )

  def vote(request: VoteRequest, ip: String): EitherT[IO, ValidationError, VoteResponse] =
    val voteValue = if request.upvote then 1 else -1
    EitherT(
      vesselRepo
        .upsertVote(ip, request.vesselHash, request.body, voteValue)
        .map(votedVessels => Either.cond(votedVessels > 0, VoteResponse(), ValidationError("Vessel not found")))
    )

  def download(request: DownloadRequest): EitherT[IO, ValidationError, DownloadResponse] = for {
    body <- parseBody(request.bodySpec)
    vessels <- EitherT.liftF(
      vesselRepo.draw(
        body,
        request.excludedHashes,
        request.take.max(0).min(maxDownloadTake),
        if (request.allowableParts.isEmpty) None
        else request.allowableParts.some,
        landedOn = request.situation.landed.map(_.terrainDetail.getOrElse(TerrainDetail())),
        requiredAnyParts = request.requiredAnyParts,
        lenient = request.situation.orbiting.exists(_.lenient)
      )
    )
    // After drawing, so that the ID is known even if the first vessel of the body has just been uploaded
    bodyId <- EitherT.liftF(bodyRepo.find(body))
  } yield DownloadResponse(
    vessels.map(drawn => UniqueVesselSpec(drawn.vessel.some, drawn.hash, drawn.bodyId, drawn.body.toSpec.some)),
    bodyId
  )

  private def sendsVersion(request: Request[IO]): Boolean =
    request.headers.get(ci"Kessleract-Version").isDefined

  // Clients up to 0.0.11 send no version and fail on fields they do not know
  private def withoutBodies(response: DownloadResponse): DownloadResponse =
    DownloadResponse(response.vessels.map(vessel => UniqueVesselSpec(vessel.vessel, vessel.hash)))

  def upload(request: UploadRequest): EitherT[IO, ValidationError, UploadResponse] =
    for
      vessel <- EitherT.fromOption(
        request.vessel,
        ValidationError("Missing vessel spec")
      )
      body <- parseBody(request.bodySpec)
      _ <- EitherT.fromEither(
        validateVesselSpec(vessel).left.map(error => ValidationError(error))
      )
      bodyId <- EitherT.liftF(bodyRepo.findOrCreate(body))
      _      <- EitherT.liftF(vesselRepo.upsertVessel(bodyId, vessel))
      tally  <- EitherT.liftF(vesselRepo.getTally(bodyId, vessel))
    yield UploadResponse(tally = tally)

  val routes: HttpRoutes[IO] =
    HttpRoutes.of[IO] {
      case req @ POST -> Root / "vesselinfo" =>
        logging(req)(
          for {
            reqBody <- req.as[kessleract.pb.service.VesselInfoRequest]
            res     <- vesselInfo(reqBody).value
            resp <- res.fold(
              err => rejected(err),
              resp => Ok(resp)
            )
          } yield resp
        )
      case req @ POST -> Root / "download" =>
        logging(req)(
          for
            reqBody <- req.as[DownloadRequest]
            res     <- download(reqBody).value
            resp <- res.fold(
              err => rejected(err),
              resp => Ok(if sendsVersion(req) then resp else withoutBodies(resp))
            )
          yield resp
        )
      case req @ POST -> Root / "upload" =>
        logging(req)(
          for {
            req <- req.as[UploadRequest]
            res <- upload(req).value
            resp <- res.fold(
              err => rejected(err),
              resp => Ok(resp)
            )
          } yield resp
        )
      case req @ POST -> Root / "vote" =>
        logging(req)(
          for {
            voteReq <- req.as[VoteRequest]
            ip = getIp(req).getOrElse("unknown")
            res <- vote(voteReq, ip).value
            resp <- res.fold(
              err => rejected(err),
              resp => Ok(resp)
            )
          } yield resp
        )
    }

  def rejected(error: ValidationError): IO[Response[IO]] =
    log.warn(s"Rejected request: ${error.message}") *> BadRequest(error.message)

  def logRequest(request: Request[IO])(requestId: RequestId): IO[Unit] =
    log.info(s"${requestId} Received request: ${request.method} ${request.uri}")

  def logging(req: Request[IO])(response: IO[Response[IO]]): IO[Response[IO]] =
    for
      requestId <- Random[IO].nextAlphaNumeric
        .replicateA(8)
        .map(_.mkString)
        .map(RequestId.apply)
      ip = getIp(req).getOrElse("unknown")
      _ <- log.info(
        s"${requestId} Processing request: ${req.method} ${req.uri} (IP: $ip)"
      )
      response <- response.handleErrorWith {
        case e: EntityLimiter.EntityTooLarge =>
          log.warn(s"${requestId} Request body exceeds ${e.limit} bytes") *> PayloadTooLarge()
        case e =>
          log.error(e)(s"${requestId} Error processing request: ${e.getMessage}") *> InternalServerError()
      }
      _ <- log.info(s"${requestId} Response status: ${response.status.code}")
    yield response

  def getIp(request: Request[IO]) = request.headers
    .get(ci"X-Forwarded-For")
    .map(_.head.value)

case class RequestId(value: String) extends AnyVal {
  override def toString: String = s"[$value]"
}

case class ValidationError(message: String)
