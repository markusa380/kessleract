import com.typesafe.sbt.packager.docker.Cmd

val Http4sVersion              = "0.23.39"
val MunitVersion               = "1.1.0"
val LogbackVersion             = "1.5.38"
val MunitCatsEffectVersion     = "2.0.0"
val CirceVersion               = "0.14.17"
val ProtobufVersion            = "4.33.0"
val FlywayVersion              = "11.15.0"
val DoobieVersion              = "1.0.0-RC10"
val ScalaPbCirceVersion        = "0.16.0"
val Log4CatsVersion            = "2.7.1"
val TestContainersScalaVersion = "0.44.1"
val ScalaTagsVersion           = "0.12.0"
val JacksonVersion             = "2.21.10"
val PostgresqlVersion          = "42.7.15"

lazy val startDevDb =
  taskKey[Unit]("Starts a local development database using Docker")
lazy val stopDevDb = taskKey[Unit]("Stops local development database")
lazy val startAdminer =
  taskKey[Unit]("Starts Adminer for local development database")
lazy val stopAdminer =
  taskKey[Unit]("Stops Adminer for local development database")

Global / onChangedBuildSource := ReloadOnSourceChanges

lazy val root = (project in file("."))
  .enablePlugins(JavaAppPackaging, DockerPlugin)
  .settings(
    organization       := "io.github.markusa380",
    name               := "kessleract-server",
    version            := "0.0.1-SNAPSHOT",
    scalaVersion       := "3.3.5",
    semanticdbEnabled  := true,
    semanticdbVersion  := scalafixSemanticdb.revision,
    dockerExposedPorts := Seq(8080),
    // Debian's JRE takes its cacerts from the system's ca-certificates, so
    // CA distrusts arrive with Debian's security updates instead of waiting
    // for a JDK vendor.
    dockerBaseImage := "debian:trixie-slim",
    dockerCommands := dockerCommands.value.flatMap {
      case cmd @ Cmd("FROM", args @ _*) if args.contains("mainstage") =>
        Seq(
          cmd,
          Cmd(
            "RUN",
            "apt-get update && apt-get install -y --no-install-recommends openjdk-21-jre-headless && rm -rf /var/lib/apt/lists/*"
          )
        )
      case other => Seq(other)
    },
    libraryDependencies ++= Seq(
      "org.scalameta"          %% "munit"                           % MunitVersion               % Test,
      "org.typelevel"          %% "munit-cats-effect"               % MunitCatsEffectVersion     % Test,
      "com.dimafeng"           %% "testcontainers-scala-munit"      % TestContainersScalaVersion % Test,
      "com.dimafeng"           %% "testcontainers-scala-postgresql" % TestContainersScalaVersion % Test,
      "org.http4s"             %% "http4s-ember-server"             % Http4sVersion,
      "org.http4s"             %% "http4s-ember-client"             % Http4sVersion,
      "org.http4s"             %% "http4s-circe"                    % Http4sVersion,
      "org.http4s"             %% "http4s-dsl"                      % Http4sVersion,
      "ch.qos.logback"          % "logback-classic"                 % LogbackVersion,
      "io.circe"               %% "circe-core"                      % CirceVersion,
      "io.circe"               %% "circe-parser"                    % CirceVersion,
      "io.circe"               %% "circe-generic"                   % CirceVersion,
      "com.google.protobuf"     % "protobuf-java"                   % ProtobufVersion,
      "com.google.protobuf"     % "protobuf-java-util"              % ProtobufVersion,
      "org.tpolecat"           %% "doobie-core"                     % DoobieVersion,
      "org.tpolecat"           %% "doobie-postgres"                 % DoobieVersion,
      "org.tpolecat"           %% "doobie-hikari"                   % DoobieVersion,
      "org.flywaydb"            % "flyway-core"                     % FlywayVersion,
      "org.flywaydb"            % "flyway-database-postgresql"      % FlywayVersion,
      "io.github.scalapb-json" %% "scalapb-circe"                   % ScalaPbCirceVersion,
      "io.github.scalapb-json" %% "scalapb-circe-macros"            % ScalaPbCirceVersion,
      "org.typelevel"          %% "log4cats-core"                   % Log4CatsVersion,
      "org.typelevel"          %% "log4cats-slf4j"                  % Log4CatsVersion,
      "net.logstash.logback"    % "logstash-logback-encoder"        % "7.4",
      "com.lihaoyi"            %% "scalatags"                       % ScalaTagsVersion
    ),
    // Flyway and doobie pin versions with known vulnerabilities, and no compatible
    // release of them brings in the fixed ones.
    dependencyOverrides ++= Seq(
      "com.fasterxml.jackson.core" % "jackson-core"     % JacksonVersion,
      "com.fasterxml.jackson.core" % "jackson-databind" % JacksonVersion,
      "org.postgresql"             % "postgresql"       % PostgresqlVersion
    ),
    assembly / assemblyMergeStrategy := {
      case "module-info.class" => MergeStrategy.discard
      case x                   => (assembly / assemblyMergeStrategy).value.apply(x)
    },
    Compile / PB.targets := Seq(
      scalapb.gen() -> (Compile / sourceManaged).value / "scalapb"
    ),
    Compile / PB.protoSources  := Seq(baseDirectory.value / ".." / "proto"),
    Compile / PB.protocVersion := "-v3.33.0",
    // Hack: https://github.com/scalapb/ScalaPB/issues/1816#issuecomment-2909209798
    Compile / PB.generate ~= { files =>
      files.filter(_.isFile).foreach { file =>
        val fileContent = IO.read(file)
        val updatedContent = fileContent.replace(
          "  _unknownFields__.parseField(tag, _input__)",
          "val _ = _unknownFields__.parseField(tag, _input__)"
        )
        IO.write(file, updatedContent)
      }
      files
    },
    Test / fork := true,
    run / fork  := true,
    startDevDb := {
      import sys.process._
      val currentContext = "docker context show".!!.trim
      checkDevDockerContext()
      val dockerCmd = "docker run --name kessleract-db --rm -d" +
        " -v kessleract_db:/var/lib/postgresql " +
        "-p 5432:5432" +
        " -e POSTGRES_USER=kessleract" +
        " -e POSTGRES_PASSWORD=kessleract" +
        " -e POSTGRES_DB=kessleract" +
        " postgres:18"
      val containerId = dockerCmd.!!.trim
      println(s"Started development database container (ID: $containerId)")
    },
    stopDevDb := {
      import sys.process._
      val currentContext = "docker context show".!!.trim
      checkDevDockerContext()
      "docker stop kessleract-db".!!
      println("Stopped development database container")
    },
    startAdminer := {
      import sys.process._
      val currentContext = "docker context show".!!.trim
      checkDevDockerContext()
      val dockerCmd = "docker run --name kessleract-adminer --rm -d" +
        " -p 8081:8080" +
        " --link kessleract-db:db" +
        " adminer"
      val containerId = dockerCmd.!!.trim
      println(s"Started Adminer container (ID: $containerId)")
      println(s"Connect using following URL: http://localhost:8081/?pgsql=db&username=kessleract&db=kessleract&ns=public and enter password 'kessleract'")
    },
    stopAdminer := {
      import sys.process._
      checkDevDockerContext()
      "docker stop kessleract-adminer".!!
      println("Stopped Adminer container")
    }
  )

val allowableDevDockerContexts = Set("default", "desktop-linux")

def checkDevDockerContext(): Unit = {
  import sys.process._
  val currentContext = "docker context show".!!.trim
  if (!allowableDevDockerContexts.contains(currentContext)) {
    throw new Exception(
      s"Current Docker context is '$currentContext' - you probably do not want to run this command here."
    )
  }
}
