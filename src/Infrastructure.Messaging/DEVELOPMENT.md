# Developing the Pitstop.Infrastructure.Messaging library
This file is for developers of the library itself. It is not part of the NuGet package. For the usage documentation and the release notes, see the [README](README.md).

## Testing a library change in the Pitstop solution

The Pitstop services reference this library as a NuGet package (version in `Directory.Packages.props`), not as a project. To try a change before publishing, use the `SwitchPackageSource` script in this folder (`.sh` for bash, `.ps1` for PowerShell):

| Command | What it does |
|---|---|
| `SwitchPackageSource local` | Packs the library from source as `<Version>-local.<timestamp>` into `Infrastructure.Messaging/.localfeed`, generates `nuget.config` in the solution folder with that feed, points `Directory.Packages.props` at the local version, adds `nuget.config` and the local feed to the .NET SDK base Docker image (`dotnet-sdk-base-dockerfile`) and restores the solution. Run it again after every library change. |
| `SwitchPackageSource online` | Points `Directory.Packages.props` back at the `<Version>` in `Infrastructure.Messaging.csproj`, removes the generated `nuget.config`, the local feed and the lines added to `dotnet-sdk-base-dockerfile`, warns if that version isn't on nuget.org yet, and restores. |
| `SwitchPackageSource status` | Shows which source is in use, by the solution and by the .NET SDK base Docker image. |

Things to know:

- Every local pack gets a new prerelease version. It never collides with the published package or an earlier local pack in the global NuGet cache, so a stale package is never used. Old `-local` versions stay in the cache; `dotnet nuget locals global-packages --clear` removes them, together with everything else in the cache.
- Local mode changes `Directory.Packages.props` and `dotnet-sdk-base-dockerfile` and adds `nuget.config`. **Switch back to `online` before committing.** `git status` shows these files as long as local mode is active.
- Docker builds use the local package too. Every service image is built `FROM` the .NET SDK base image, which has `Directory.Packages.props`, `nuget.config` and the local feed in its root folder, so `dotnet restore` in the service images finds them. The service Dockerfiles don't change. **Rebuild the images (`scripts/RebuildAllDockerImages`) after every switch and every local pack**, otherwise the images keep the previous package.
- The script never overwrites or removes a `nuget.config` that it didn't generate.
- Typical release flow: change the library, bump `<Version>`, add the release notes to the [README](README.md#release-notes), `SwitchPackageSource local`, build and test the solution, publish the package, `SwitchPackageSource online`, commit.
