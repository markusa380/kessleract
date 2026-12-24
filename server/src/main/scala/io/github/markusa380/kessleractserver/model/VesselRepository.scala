package io.github.markusa380.kessleractserver.model

import cats.data.NonEmptySeq
import cats.effect.IO
import doobie._
import doobie.hikari.HikariTransactor
import doobie.implicits._
import doobie.postgres.implicits._
import io.github.markusa380.kessleractserver.vesselHash
import kessleract.pb.messages._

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
      SELECT COALESCE(SUM(vote), 0) FROM vessel_votes WHERE body = $bodyId AND vessel_hash = $hash
    """.query[Int].unique.transact(transactor)
  }

  // Upsert a vote for a vessel
  def upsertVote(ip: String, vesselHash: Int, body: Int, vote: Int): IO[Unit] = {
    sql"""
      INSERT INTO vessel_votes (ip, vessel_hash, body, vote)
      VALUES ($ip, $vesselHash, $body, $vote)
      ON CONFLICT (ip, vessel_hash, body)
      DO UPDATE SET vote = EXCLUDED.vote
    """.update.run.transact(transactor).void
  }

  // Get vessels for a body, excluding hashes, drawn randomly, weighted by vote tally
  def getVesselsWithVotes(
      bodyId: Int,
      excludedHashes: Seq[Int],
      take: Int,
      allowablePartsOpt: Option[Seq[String]],
      landedOn: Option[TerrainDetail],
      requiredAnyParts: Seq[String] = Seq.empty
  ): IO[List[(Int, VesselSpec, Int)]] = {
    val exclusion = NonEmptySeq.fromSeq(excludedHashes).fold(fr0"")(neExcludedHashes => fr"AND NOT ${Fragments.in(fr"v.vessel_hash", neExcludedHashes)}")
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
        SELECT v.vessel_hash, v.vessel_spec, COALESCE(vv.tally, 0) AS tally
        FROM vessel v
        LEFT JOIN (
          SELECT vessel_hash, body, SUM(vote) AS tally
          FROM vessel_votes
          GROUP BY vessel_hash, body
        ) vv ON v.vessel_hash = vv.vessel_hash AND v.body_id = vv.body
        WHERE v.body_id = $bodyId $situationFilter $exclusion $partsFilter $requiredPartsFilter
        -- Weighted random sampling (Efraimidis-Spirakis): the chance to be drawn is proportional to the weight
        ORDER BY power(random(), 1.0 / GREATEST($baseWeight + $weightPerVote * COALESCE(vv.tally, 0), $minimumWeight)) DESC
        LIMIT $take
      """.query[(Int, Array[Byte], Int)].to[List].transact(transactor).map { rows =>
      rows.map { case (hash, bytes, tally) =>
        (hash, VesselSpec.parseFrom(bytes), tally)
      }
    }
  }

  // Get the total count of vessels
  def getVehicleCount: IO[Int] = {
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
