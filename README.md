- [SpaceDock](https://spacedock.info/mod/4016/Kessleract)
- [KSP Forum thread](https://forum.kerbalspaceprogram.com/topic/229073-1125-kessleract-discover-abandoned-vessels/)
- [Discord](https://discord.gg/eTAm7NVpzM): Discussions, screenshots, issue tracker and feedback

## Setup

If you use Nix, can use `nix develop` to install all requirements.

Otherwise, you need to install the following:
- docker
- sbt 1.10.7+
- OpenJDK 21
- protobuf v30
- .NET SDK 8

## Client

In KessleractClient.csproj, replace the value of the `KSPBasePath` property with the path to your KSP installation.

From within the `client` directory, run:

- `dotnet build` to build the plugin and copy all files for the plugin into your KSP GameData

## Server
From within the `server` directory, run:

- `sbt compile` to compile the server application.
- `sbt startDevDb` to start the development database on localhost
- `sbt startAdminer` to start the database administration interface
- `sbt run` to run the server application (stop with Ctrl+C)
- `sbt stopDevDb` to stop the development database
- `sbt stopAdminer` to stop the database administration interface
- `sbt Docker/publishLocal` to build the server's Docker image locally

## Release

Publishing a GitHub release releases the client: `.github/workflows/release.yml`
builds it, attaches the zip to the release and uploads it to SpaceDock. The tag
is the version, e.g. `0.0.12`, and the release notes are the changelog.

`.github/workflows/settings-page.yml` also publishes the
[settings page](https://markusa380.github.io/kessleract/settings/) for each
release, or when started by hand. `settings-page` generates it from the
definitions in `client/Settings`. To preview it, run
`dotnet run --project settings-page -- dev settings.html`.

The workflow logs in to SpaceDock with the repository secrets
`SPACEDOCK_USERNAME` and `SPACEDOCK_PASSWORD`.

## Deployment

Every push to `main` deploys the server to the homelab:
`.github/workflows/deploy.yml` builds the image with `sbt Docker/publishLocal`
and hands it to the shared workflow in
[homelab-ci](https://github.com/markusa380/homelab-ci), which pushes it to the
homelab's registry and rolls it out.

The production configuration (environment, PostgreSQL, the database password
and the route for `kessleract.click` with its rate limit) is in the private
homelab-apps repository, `modules/apps/kessleract.nix`.