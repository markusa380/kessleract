package io.github.markusa380.kessleractserver

import kessleract.pb.messages.BodySpec
import kessleract.pb.service.DownloadRequest
import munit.CatsEffectSuite

class BodiesSuite extends CatsEffectSuite {

  test("rounding absorbs float noise and keeps infinity") {
    assertEquals(BodyFingerprint.round(3531599999999.9995), 3.5316e12)
    assertEquals(BodyFingerprint.round(84159286.479630485), 84159300.0)
    assertEquals(BodyFingerprint.round(Double.PositiveInfinity), Double.PositiveInfinity)
  }

  test("body names are normalized to Latin letters, digits and inner spaces") {
    assertEquals(BodyFingerprint.normalizeName("Scott Münley"), "Scott Münley")
    assertEquals(BodyFingerprint.normalizeName("Scott Mu\u0308nley"), "Scott Münley")
    assertEquals(BodyFingerprint.normalizeName("Beyoncé"), "Beyoncé")
    assertEquals(BodyFingerprint.normalizeName("Ñandú Øresund ß"), "Ñandú Øresund ß")
    assertEquals(BodyFingerprint.normalizeName("Kerbin Ж"), "Kerbin")
    assertEquals(BodyFingerprint.normalizeName("Arvad\uFFFDs Helm"), "Arvads Helm")
    assertEquals(BodyFingerprint.normalizeName("S/0-S1"), "S0S1")
    assertEquals(BodyFingerprint.normalizeName(" Ker\u200Bbin\u202E\t"), "Kerbin")
  }

  test("a body spec with an infinite sphere of influence parses from JSON") {
    val json =
      """{"bodySpec": {"name": "Sun", "radius": 261600000, "gravParameter": 1.1723327948324905E+18, "minOrbitalDistance": 2327032644.0929065, "sphereOfInfluence": "Infinity"}}"""
    val request = scalapb_circe.JsonFormat.fromJsonString[DownloadRequest](json)
    assertEquals(request.getBodySpec.sphereOfInfluence, Double.PositiveInfinity)
    assert(validateBodySpec(request.getBodySpec).isRight)
  }

  test("invalid body specs are rejected") {
    val valid = BodySpec("Kerbin", 600000, 3.5316e12, 670000, 84159286)
    assert(validateBodySpec(valid).isRight)
    assert(validateBodySpec(valid.copy(name = "")).isLeft)
    assert(validateBodySpec(valid.copy(name = " \u200B/ ")).isLeft)
    assert(validateBodySpec(valid.copy(name = "x" * 65)).isLeft)
    assert(validateBodySpec(valid.copy(radius = Double.NaN)).isLeft)
    assert(validateBodySpec(valid.copy(gravParameter = Double.PositiveInfinity)).isLeft)
    assert(validateBodySpec(valid.copy(sphereOfInfluence = Double.NaN)).isLeft)
  }

  test("old clients' body indices are used as they are") {
    assertEquals(BodyRef.parse(None, 1), Right(BodyRef.Legacy(1)))
    assert(BodyRef.parse(None, 17).isLeft)
  }
}
