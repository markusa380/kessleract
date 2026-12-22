package io.github.markusa380.kessleractserver.model

import cats.effect.IO
import cats.syntax.all._
import doobie._
import doobie.hikari.HikariTransactor
import doobie.implicits._
import io.github.markusa380.kessleractserver.BodyFingerprint

class BodyRepository(transactor: HikariTransactor[IO]) {

  def find(fingerprint: BodyFingerprint): IO[Option[Int]] =
    findQuery(fingerprint).transact(transactor)

  def findOrCreate(fingerprint: BodyFingerprint): IO[Int] =
    findQuery(fingerprint)
      .flatMap(_.fold(create(fingerprint))(_.pure[ConnectionIO]))
      .transact(transactor)

  // A concurrent upload can create the same body between the lookup and the insert
  private def create(fingerprint: BodyFingerprint): ConnectionIO[Int] =
    insertQuery(fingerprint).flatMap(_.fold(findExisting(fingerprint))(_.pure[ConnectionIO]))

  private def findExisting(fingerprint: BodyFingerprint): ConnectionIO[Int] =
    findQuery(fingerprint).map(_.getOrElse(sys.error(s"Body not found after insert: $fingerprint")))

  private def insertQuery(fingerprint: BodyFingerprint): ConnectionIO[Option[Int]] = {
    import fingerprint._
    sql"""
      INSERT INTO body (name, radius, grav_parameter, min_orbital_distance, sphere_of_influence)
      VALUES ($name, $radius, $gravParameter, $minOrbitalDistance, $sphereOfInfluence)
      ON CONFLICT (name, radius, grav_parameter, min_orbital_distance, sphere_of_influence) DO NOTHING
      RETURNING id
    """.query[Int].option
  }

  private def findQuery(fingerprint: BodyFingerprint): ConnectionIO[Option[Int]] = {
    import fingerprint._
    sql"""
      SELECT id FROM body
      WHERE name = $name
        AND radius = $radius
        AND grav_parameter = $gravParameter
        AND min_orbital_distance = $minOrbitalDistance
        AND sphere_of_influence = $sphereOfInfluence
    """.query[Int].option
  }
}
