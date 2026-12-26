package io.github.markusa380.kessleractserver.model

import cats.data.NonEmptySeq
import cats.effect.IO
import doobie._
import doobie.hikari.HikariTransactor
import doobie.implicits._
import doobie.postgres.implicits._
import io.github.markusa380.kessleractserver.BodyFingerprint
import io.github.markusa380.kessleractserver.vesselHash
import kessleract.pb.messages._

case class DrawnVessel(bodyId: Int, body: BodyFingerprint, hash: Int, vessel: VesselSpec, tally: Int)

object VesselRepository {
  val baseWeight    = 1.0
  val weightPerVote = 0.3
  val minimumWeight = 0.1
}

class VesselRepository(transactor: HikariTransactor[IO]) {
  import VesselRepository._

  def alreadyExists(bodyId: Int, vessel: VesselSpec): IO[Boolean] = {
    val hash = vesselHash(vessel)
    sql"""
      SELECT COUNT(*) FROM vessel WHERE body_id = $bodyId AND vessel_hash = $hash
    """.query[Int].unique.transact(transactor).map(_ > 0)
  }

  def getTally(bodyId: Int, vessel: VesselSpec): IO[Int] = {
    val hash = vesselHash(vessel)
    sql"""
      SELECT COALESCE(SUM(vote), 0) FROM vessel_votes WHERE body_id = $bodyId AND vessel_hash = $hash
    """.query[Int].unique.transact(transactor)
  }

  // Upsert a vote for a vessel. Returns the number of vessels voted on.
  // For backwards compatibility, the body is optional: without it, the vote applies to all vessels with the hash
  def upsertVote(ip: String, vesselHash: Int, bodyId: Option[Int], vote: Int): IO[Int] = {
    val bodyFilter = bodyId.fold(fr0"")(id => fr"AND body_id = $id")
    sql"""
      INSERT INTO vessel_votes (ip, body_id, vessel_hash, vote)
      SELECT $ip, body_id, vessel_hash, $vote FROM vessel WHERE vessel_hash = $vesselHash $bodyFilter
      ON CONFLICT (ip, vessel_hash, body_id)
      DO UPDATE SET vote = EXCLUDED.vote
    """.update.run.transact(transactor)
  }

  // Get vessels for a body, excluding hashes, drawn randomly, weighted by vote tally.
  // Vessels of resized bodies only fill up what the exact body leaves open
  def draw(
      body: BodyFingerprint,
      excludedHashes: Seq[Int],
      take: Int,
      allowablePartsOpt: Option[Seq[String]],
      landedOn: Option[TerrainDetail],
      requiredAnyParts: Seq[String] = Seq.empty,
      lenient: Boolean = false
  ): IO[List[DrawnVessel]] = {
    val isExactBody =
      fr"""(b.name, b.radius, b.grav_parameter, b.min_orbital_distance, b.sphere_of_influence)
        = (${body.name}, ${body.radius}, ${body.gravParameter}, ${body.minOrbitalDistance}, ${body.sphereOfInfluence})"""
    val bodyFilter = if lenient then fr"b.name = ${body.name}" else isExactBody
    val exclusion  = NonEmptySeq.fromSeq(excludedHashes).fold(fr0"")(neExcludedHashes => fr"AND NOT ${Fragments.in(fr"v.vessel_hash", neExcludedHashes)}")
    val partsFilter = allowablePartsOpt match {
      // For backwards compatibility, also allow vessels with NULL parts
      case Some(allowableParts) => fr"AND (parts IS NULL OR parts <@ ${allowableParts.toList}::text[])"
      case None                 => fr0""
    }
    val requiredPartsFilter = if requiredAnyParts.isEmpty then fr0"" else fr"AND parts && ${requiredAnyParts.toList}::text[]"
    val situationFilter = landedOn match {
      case Some(detail) =>
        fr"AND v.landed AND v.terrain_min_subdivision = ${detail.minSubdivision} AND v.terrain_max_subdivision = ${detail.maxSubdivision}"
      case None => fr"AND NOT v.landed"
    }
    sql"""
        SELECT
          b.id, b.name, b.radius, b.grav_parameter, b.min_orbital_distance, b.sphere_of_influence,
          v.vessel_hash, v.vessel_spec, COALESCE(vv.tally, 0) AS tally
        FROM vessel v
        JOIN body b ON b.id = v.body_id
        LEFT JOIN (
          SELECT vessel_hash, body_id, SUM(vote) AS tally
          FROM vessel_votes
          GROUP BY vessel_hash, body_id
        ) vv ON v.vessel_hash = vv.vessel_hash AND v.body_id = vv.body_id
        WHERE $bodyFilter $situationFilter $exclusion $partsFilter $requiredPartsFilter
        -- Weighted random sampling (Efraimidis-Spirakis): the chance to be drawn is proportional to the weight
        ORDER BY $isExactBody DESC, power(random(), 1.0 / GREATEST($baseWeight + $weightPerVote * COALESCE(vv.tally, 0), $minimumWeight)) DESC
        LIMIT $take
      """.query[(Int, BodyFingerprint, Int, Array[Byte], Int)].to[List].transact(transactor).map { rows =>
      rows.map { case (bodyId, body, hash, bytes, tally) =>
        DrawnVessel(bodyId, body, hash, VesselSpec.parseFrom(bytes), tally)
      }
    }
  }

  // Get the total count of vessels
  def getVesselCount: IO[Int] = {
    sql"SELECT COUNT(*) FROM vessel".query[Int].unique.transact(transactor)
  }

  // Get total upvotes and downvotes
  def getVoteCounts: IO[(Int, Int)] = {
    sql"""
          SELECT
            SUM(CASE WHEN vote = 1 THEN 1 ELSE 0 END) AS upvotes,
            SUM(CASE WHEN vote = -1 THEN 1 ELSE 0 END) AS downvotes
          FROM vessel_votes
        """.query[(Int, Int)].unique.transact(transactor)
  }

  // Insert or update vessel
  def upsertVessel(bodyId: Int, vessel: VesselSpec): IO[Unit] = {
    val hash            = vesselHash(vessel)
    val parts           = vessel.partSpecs.map(_.name).toList
    val vesselSpecBytes = vessel.toByteArray
    val landed          = vessel.location.isLandedSpec
    val terrainDetail   = vessel.location.landedSpec.flatMap(_.terrainDetail)
    val minSubdivision  = terrainDetail.map(_.minSubdivision)
    val maxSubdivision  = terrainDetail.map(_.maxSubdivision)
    sql"""
      INSERT INTO vessel (body_id, vessel_hash, vessel_spec, parts, landed, terrain_min_subdivision, terrain_max_subdivision)
      VALUES ($bodyId, $hash, $vesselSpecBytes, $parts, $landed, $minSubdivision, $maxSubdivision)
      ON CONFLICT (body_id, vessel_hash)
      DO UPDATE SET
        vessel_spec = EXCLUDED.vessel_spec,
        landed = EXCLUDED.landed,
        terrain_min_subdivision = EXCLUDED.terrain_min_subdivision,
        terrain_max_subdivision = EXCLUDED.terrain_max_subdivision
    """.update.run.transact(transactor).void
  }
}
