package io.github.markusa380.kessleractserver

import kessleract.pb.messages._
import munit.FunSuite

class ValidatorSuite extends FunSuite {

  val landing = LandedSpec(
    latitude = -12.5,
    longitude = 170.0,
    terrainHeight = 1234.5,
    altitude = 1237.0,
    rotation = Some(Quaternion(w = 1.0f)),
    terrainDetail = Some(TerrainDetail(minSubdivision = 1, maxSubdivision = 10))
  )

  def isValid(landing: LandedSpec): Boolean = validateLocation(VesselSpec.Location.LandedSpec(landing)).isRight

  test("a complete landing location is valid") {
    assert(isValid(landing))
  }

  test("a vessel without any location is invalid") {
    assert(validateLocation(VesselSpec.Location.Empty).isLeft)
  }

  test("landing locations with impossible values are invalid") {
    assert(!isValid(landing.copy(latitude = 91.0)))
    assert(!isValid(landing.copy(longitude = 181.0)))
    assert(!isValid(landing.copy(latitude = Double.NaN)))
    assert(!isValid(landing.copy(terrainHeight = Double.PositiveInfinity)))
    assert(!isValid(landing.copy(altitude = 0.0)))
    assert(!isValid(landing.copy(altitude = Double.NaN)))
    assert(!isValid(landing.copy(rotation = None)))
    assert(!isValid(landing.copy(terrainDetail = None)))
    assert(!isValid(landing.copy(terrainDetail = Some(TerrainDetail()))))
  }

  test("the rejection of a long attachment node name identifies the part and the name") {
    val name = "top, 0, " + "m" * 100
    assertEquals(
      validateAttachNode("fuelTank", name),
      Left(s"Attachment node name exceeds maximum length of 100 characters, found: 108 on part fuelTank: $name")
    )
  }

  test("the rejection of a long attachment node name contains only the start of a very long name") {
    val name = "top, 0, " + "m" * 1000
    assert(validateAttachNode("fuelTank", name).left.exists(_.endsWith(s": ${name.take(200)}")))
  }

  test("attachment nodes with long mesh names are valid") {
    assert(validateAttachNode("fuselage", "srfAttach, 199,aftFuselageCOLLIDER.001_Cube.028_None").isRight)
  }
}
