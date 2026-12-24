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

  def lookupBody(spec: Option[BodySpec], legacyIndex: Int): IO[Option[Int]] =
    BodyRef.parse(spec, legacyIndex) match
      case Left(_)                   => IO.pure(None)
      case Right(BodyRef.Legacy(id)) => IO.pure(Some(id))
      case Right(BodyRef.Spec(fp))   => bodyRepo.find(fp)

  def vesselInfo(
      request: VesselInfoRequest
  ): EitherT[IO, ValidationError, VesselInfoResponse] = for {
    vessel <- EitherT.fromOption(
      request.vessel,
      ValidationError("Missing vessel spec")
    )
    isValid = validateVesselSpec(vessel).isRight && BodyRef.parse(request.bodySpec, request.body).isRight
    bodyId <- EitherT.liftF(lookupBody(request.bodySpec, request.body))
    alreadyExists <- EitherT.liftF(
      bodyId.fold(IO.pure(false))(vesselRepo.alreadyExists(_, vessel))
    )
    tally <- EitherT.liftF(bodyId.fold(IO.pure(0))(vesselRepo.getTally(_, vessel)))
  } yield VesselInfoResponse(
    alreadyUploaded = alreadyExists,
    votes = tally,
    canUpload = isValid
  )

  def vote(request: VoteRequest, ip: String): IO[Unit] =
    val vesselHash = request.vesselHash
    val voteValue  = if request.upvote then 1 else -1
    lookupBody(request.bodySpec, request.body).flatMap {
      case Some(bodyId) => vesselRepo.upsertVote(ip, vesselHash, bodyId, voteValue)
      case None         => IO.unit
    }

  def downloadWithVotes(request: DownloadRequest): IO[DownloadResponse] =
    lookupBody(request.bodySpec, request.body).flatMap {
      case None => IO.pure(DownloadResponse())
      case Some(bodyId) =>
        for
          vesselsWithVotes <- vesselRepo.getVesselsWithVotes(
            bodyId,
            request.excludedHashes,
            request.take.max(0).min(maxDownloadTake),
            if (request.allowableParts.isEmpty) None
            else request.allowableParts.some,
            landedOn = request.situation.landed.map(_.terrainDetail.getOrElse(TerrainDetail())),
            requiredAnyParts = request.requiredAnyParts
          )
          uniqueVessels = vesselsWithVotes
            .map { case (hash, vessel, tally) =>
              UniqueVesselSpec(vessel.some, hash)
            }
        yield DownloadResponse(uniqueVessels)
    }

  def upload(request: UploadRequest): EitherT[IO, ValidationError, UploadResponse] =
    for
      vessel <- EitherT.fromOption(
        request.vessel,
        ValidationError("Missing vessel spec")
      )
      bodyRef <- EitherT.fromEither(
        BodyRef.parse(request.bodySpec, request.body).left.map(error => ValidationError(error))
      )
      _ <- EitherT.fromEither(
        validateVesselSpec(vessel).left.map(error => ValidationError(error))
      )
      bodyId <- EitherT.liftF(bodyRef match
        case BodyRef.Legacy(id) => IO.pure(id)
        case BodyRef.Spec(fp)   => bodyRepo.findOrCreate(fp))
      _     <- EitherT.liftF(vesselRepo.upsertVessel(bodyId, vessel))
      tally <- EitherT.liftF(vesselRepo.getTally(bodyId, vessel))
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
            req  <- req.as[DownloadRequest]
            resp <- downloadWithVotes(req)
            resp <- Ok(resp)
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
            _    <- vote(voteReq, ip)
            resp <- Ok(VoteResponse())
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
