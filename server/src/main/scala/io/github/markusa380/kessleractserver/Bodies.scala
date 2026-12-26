package io.github.markusa380.kessleractserver

import kessleract.pb.messages.BodySpec

import java.math.MathContext
import java.math.RoundingMode
import java.text.Normalizer

/** Same as BodySpec, but with rounded values and a normalized name, ensuring small differences do not create distinct bodies.
  */
case class BodyFingerprint(
    name: String,
    radius: Double,
    gravParameter: Double,
    minOrbitalDistance: Double,
    sphereOfInfluence: Double
):
  def toSpec: BodySpec = BodySpec(name, radius, gravParameter, minOrbitalDistance, sphereOfInfluence)

object BodyFingerprint:
  val significantDigits = 6

  def round(value: Double): Double =
    if value.isInfinite then value
    else BigDecimal(value).round(MathContext(significantDigits, RoundingMode.HALF_EVEN)).toDouble

  def normalizeName(name: String): String =
    Normalizer
      .normalize(name, Normalizer.Form.NFC)
      .replaceAll("[^\\p{IsLatin}0-9 ]", "")
      .strip

  def of(spec: BodySpec): BodyFingerprint =
    BodyFingerprint(
      name = normalizeName(spec.name),
      radius = round(spec.radius),
      gravParameter = round(spec.gravParameter),
      minOrbitalDistance = round(spec.minOrbitalDistance),
      sphereOfInfluence = round(spec.sphereOfInfluence)
    )

  def parse(spec: Option[BodySpec]): Either[String, BodyFingerprint] =
    spec
      .toRight("Missing body spec, please update Kessleract")
      .flatMap(s => validateBodySpec(s).map(_ => of(s)))
