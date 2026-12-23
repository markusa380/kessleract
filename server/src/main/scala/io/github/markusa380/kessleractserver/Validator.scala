package io.github.markusa380.kessleractserver

import kessleract.pb.{messages => pb}

val vesselPartBound         = 50.0
val rotationBound           = 1000.0
val maxVesselParts          = 200
val minVesselParts          = 3
val maxPartNameLength       = 50
val maxAttachNodeNameLength = 50
val moduleVariantNameLength = 50
val maxTerrainHeight        = 1000000.0
val maxHeightAboveTerrain   = 100.0

def validateVesselSpec(vessel: pb.VesselSpec): Either[String, Unit] = for {
  _ <- Either.cond(vessel.partSpecs.size >= minVesselParts, (), s"Vessel must have at least $minVesselParts parts, found: ${vessel.partSpecs.size}")
  _ <- Either.cond(vessel.partSpecs.size <= maxVesselParts, (), s"Vessel cannot have more than $maxVesselParts parts, found: ${vessel.partSpecs.size}")
  _ <- vessel.partSpecs
    .map(validatePart)
    .foldLeft[Either[String, Unit]](Right(())) { (acc, res) =>
      for {
        _ <- acc
        _ <- res
      } yield ()
    }
  _ <- validateLocation(vessel.location)
} yield ()

def validateLocation(location: pb.VesselSpec.Location): Either[String, Unit] = location match {
  case pb.VesselSpec.Location.OrbitSpec(orbit)    => validateOrbit(orbit)
  case pb.VesselSpec.Location.LandedSpec(landing) => validateLanding(landing)
  case pb.VesselSpec.Location.Empty               => Left("Missing orbit or landing location")
}

def validateLanding(landing: pb.LandedSpec): Either[String, Unit] = for {
  _ <- Either.cond(landing.latitude >= -90 && landing.latitude <= 90, (), "Latitude must be in [-90, 90]")
  _ <- Either.cond(landing.longitude >= -180 && landing.longitude <= 180, (), "Longitude must be in [-180, 180]")
  _ <- Either.cond(math.abs(landing.terrainHeight) <= maxTerrainHeight, (), s"Terrain height must be in [-$maxTerrainHeight, $maxTerrainHeight]")
  _ <- Either.cond(
    math.abs(landing.altitude - landing.terrainHeight) <= maxHeightAboveTerrain,
    (),
    s"Altitude must be within $maxHeightAboveTerrain meters of the terrain height"
  )
  _ <- Either.cond(
    landing.terrainDetail.exists(detail => detail.minSubdivision > 0 && detail.maxSubdivision > detail.minSubdivision),
    (),
    "Terrain detail must have a minimum subdivision above 0 and a higher maximum subdivision"
  )
  _ <- landing.rotation.fold(Left("Landed vessel rotation cannot be empty"))(validatePartRotation)
} yield ()

def validatePart(
    part: pb.PartSpec
): Either[String, Unit] = for {
  _ <- Either.cond(part.name.nonEmpty, (), "Part name cannot be empty")
  _ <- Either.cond(part.name.length <= maxPartNameLength, (), s"Part name exceeds maximum length of $maxPartNameLength characters")
  _ <- part.position.fold(Left("Part position cannot be empty"))(validatePartPosition)
  _ <- part.rotation.fold(Left("Part rotation cannot be empty"))(validatePartRotation)
  _ <- part.attachments.foldLeft[Either[String, Unit]](Right(())) { (acc, attachment) =>
    acc.flatMap(_ => validateAttachNode(attachment))
  }
  _ <- part.surfaceAttachment.fold(Right(()))(validateAttachNode)
  _ <- part.moduleVariantName.fold(Right(())) { variantName =>
    Either.cond(
      variantName.length <= moduleVariantNameLength,
      (),
      s"Module variant name exceeds maximum length of $moduleVariantNameLength characters"
    )
  }

} yield ()

def validateAttachNode(name: String): Either[String, Unit] = for {
  _ <- Either.cond(name.nonEmpty, (), "Attachment node name cannot be empty")
  _ <- Either.cond(name.length <= maxAttachNodeNameLength, (), s"Attachment node name exceeds maximum length of $maxAttachNodeNameLength characters")
  _ <- name match {
    case s"$id,$idx,$mesh" if idx.trim.toIntOption.isDefined => Right(())
    case s"$id,$idx" if idx.trim.toIntOption.isDefined       => Right(())
    case _                                                   => Left(s"Attachment node name has invalid format: $name")
  }

} yield ()

def validatePartPosition(position: pb.Vector3): Either[String, Unit] = for {
  _ <- Either.cond(position.x >= -vesselPartBound && position.x <= vesselPartBound, (), s"Part position X out of bounds: ${position.x}")
  _ <- Either.cond(position.y >= -vesselPartBound && position.y <= vesselPartBound, (), s"Part position Y out of bounds: ${position.y}")
  _ <- Either.cond(position.z >= -vesselPartBound && position.z <= vesselPartBound, (), s"Part position Z out of bounds: ${position.z}")
} yield ()

def validatePartRotation(rotation: pb.Quaternion): Either[String, Unit] = for {
  _ <- Either.cond(rotation.x >= -rotationBound && rotation.x <= rotationBound, (), s"Part rotation X out of bounds: ${rotation.x}")
  _ <- Either.cond(rotation.y >= -rotationBound && rotation.y <= rotationBound, (), s"Part rotation Y out of bounds: ${rotation.y}")
  _ <- Either.cond(rotation.z >= -rotationBound && rotation.z <= rotationBound, (), s"Part rotation Z out of bounds: ${rotation.z}")
  _ <- Either.cond(rotation.w >= -rotationBound && rotation.w <= rotationBound, (), s"Part rotation W out of bounds: ${rotation.w}")
} yield ()

def validateOrbit(orbit: pb.OrbitSpec): Either[String, Unit] = for {
  _ <- Either.cond(orbit.semiMajorAxis > 0, (), "Orbit semi-major axis must be positive")
  _ <- Either.cond(orbit.eccentricity >= 0 && orbit.eccentricity < 1, (), "Orbit eccentricity must be in [0, 1)")
  _ <- Either.cond(orbit.inclination >= 0 && orbit.inclination <= 180, (), "Orbit inclination must be in [0, 180]")
  _ <- Either.cond(orbit.argumentOfPeriapsis >= 0 && orbit.argumentOfPeriapsis < 360, (), "Orbit argument of periapsis must be in [0, 360)")
  _ <- Either.cond(orbit.longitudeOfAscendingNode >= 0 && orbit.longitudeOfAscendingNode < 360, (), "Orbit longitude of ascending node must be in [0, 360)")
  _ <- Either.cond(orbit.meanAnomalyAtEpoch >= 0 && orbit.meanAnomalyAtEpoch < 360, (), "Orbit mean anomaly at epoch must be in [0, 360)")
} yield ()

val maxBodyNameLength = 64

def validateLegacyBody(body: Int): Either[String, Unit] =
  val validBodies = Set.range(0, 17)
  if validBodies.contains(body) then Right(())
  else Left(s"Invalid body ID: $body")

def validateBodySpec(body: pb.BodySpec): Either[String, Unit] =
  val name = BodyFingerprint.normalizeName(body.name)
  for {
    _ <- Either.cond(name.nonEmpty, (), s"Body name is empty after normalization: ${body.name}")
    _ <- Either.cond(name.length <= maxBodyNameLength, (), s"Body name exceeds maximum length of $maxBodyNameLength characters")
    _ <- Either.cond(body.radius.isFinite && body.radius > 0, (), s"Body radius must be positive: ${body.radius}")
    _ <- Either.cond(body.gravParameter.isFinite && body.gravParameter > 0, (), s"Body gravitational parameter must be positive: ${body.gravParameter}")
    _ <- Either.cond(body.minOrbitalDistance.isFinite && body.minOrbitalDistance > 0, (), s"Body minimum orbital distance must be positive: ${body.minOrbitalDistance}")
    _ <- Either.cond(body.sphereOfInfluence > 0, (), s"Body sphere of influence must be positive: ${body.sphereOfInfluence}")
  } yield ()
