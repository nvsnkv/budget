# Docker Release Guide

This guide explains how to use the `release-docker-images.sh` script to build and publish Docker images for the Budget application.

A PowerShell equivalent, `Release-DockerImages.ps1`, lives next to it for Windows users. Both scripts do the same thing; parameter names map directly (`--version 1.2.3` ↔ `-Version "1.2.3"`, `--release` ↔ `-Release`, `--skip-push` ↔ `-SkipPush`, `--cleanup-old-images` ↔ `-CleanupOldImages`, etc.). Examples below use the bash variant.

## Prerequisites

- Bash (Linux/Mac) or PowerShell 7+ (Windows)
- Docker installed and running
- Access to a Docker registry (Docker Hub, GitHub Container Registry, or private registry)

## Quick Start

### First Time Setup

1. Navigate to the Hosts directory:
```bash
cd src/Hosts
```

2. Run the script (it will prompt for registry configuration):
```bash
./release-docker-images.sh
```

3. When prompted, provide:
   - **Docker Registry URL**: e.g., `docker.io`, `ghcr.io`, or your private registry
   - **Registry Username**: Your Docker registry username
   - **Registry Password**: Your Docker registry password (hidden input)
   - **Image Namespace**: e.g., `mycompany/budget` or just your username

The script will save these settings in `docker-registry-config.json` for future use.

## Usage Examples

### Build and Push with Auto-Generated Version (Regular Build)
```bash
./release-docker-images.sh
```
Generates the next build version (`Year.Month.N.B`, e.g., `2026.12.1.1`).

### Cut a Release
```bash
./release-docker-images.sh --release
```
Generates the next release version (`Year.Month.N`, e.g., `2026.12.1`) instead of a build
version. The release number (the third component) only advances when this flag is passed.

### Build and Push with Specific Version
```bash
./release-docker-images.sh --version 1.2.3
```
The explicit version is used verbatim and may use any format, including 4-part versions
(e.g., `--version 9.9.9.9`).

### Build Locally Without Pushing
```bash
./release-docker-images.sh --skip-push
```

### Push Previously Built Images
```bash
./release-docker-images.sh --skip-build --version 1.2.3
```

### Reconfigure Registry Settings
```bash
./release-docker-images.sh --configure-registry
```

## Parameters

| Parameter | Description | Default |
|-----------|-------------|---------|
| `--version <v>` | Version tag for the image (used verbatim; any format, incl. 4-part e.g. `2026.12.1.1`) | Auto-generated: `Year.Month.N.B` for regular builds (e.g., `2026.10.1.1`) or `Year.Month.N` with `--release` (e.g., `2026.10.1`) |
| `--release`, `-r` | Produce a release version (`Year.Month.N`) instead of a regular build (`Year.Month.N.B`); the release number only advances with this flag (`-Release` in PowerShell) | `false` |
| `--skip-build` | Skip building the image, only push an existing one | `false` |
| `--skip-push` | Build the image but don't push to registry | `false` |
| `--configure-registry` | Force reconfiguration of registry settings | `false` |
| `--cleanup-old-images` | Remove old local Docker images, keeping the most recent versions | `false` |
| `--keep-versions <n>` | Number of recent versions to keep when cleaning up | `5` |

## What the Script Does

1. **Validates Environment**: Checks that Docker is installed and accessible
2. **Loads/Creates Configuration**: Uses saved registry config or prompts for new configuration
3. **Builds the Server Image** (single multi-stage build):
   - Uses `NVs.Budget.Hosts.Web.Server/Dockerfile`
   - Build context: Repository root (see the root `.dockerignore`; `.git` is intentionally included so GitVersion can derive the assembly version)
   - Stage 1 (node): builds the Angular client production bundle
   - Stage 2 (sdk): publishes the .NET server
   - Final stage: aspnet runtime with the client assets embedded in `/app/wwwroot`
   - Stamps the image with the version via the `VERSION` build arg (see [Version Stamping](#version-stamping))
   - Tags as `budget-server:<version>`
4. **Logs into Registry**: Authenticates with the configured Docker registry
5. **Pushes Server Image**: Tags and pushes the server image (which includes the embedded client) to the registry

## Registry Configuration

The scripts store registry credentials in `docker-registry-config.json`. This file contains:
- Registry URL
- Username
- Password
- Namespace/repository path
- Configuration date

**⚠️ Security Note**: the two scripts store the password differently:
- `release-docker-images.sh` stores it in plain text (`Password`) because Linux has no DPAPI; the file is created with `600` permissions (owner-only). You can also keep the password out of the file entirely and supply it via the `DOCKER_REGISTRY_PASSWORD` environment variable at run time.
- `Release-DockerImages.ps1` stores it Windows-DPAPI-encrypted (`EncryptedPassword`), decryptable only by the same user on the same machine.

Do not commit this file to version control.

## Configuration File Location

- **Config File**: `src/Hosts/docker-registry-config.json`
- **Scripts**: `src/Hosts/release-docker-images.sh` (bash) and `src/Hosts/Release-DockerImages.ps1` (PowerShell)

## Docker Registry Examples

### Docker Hub
```
Registry: docker.io
Username: your-dockerhub-username
Namespace: your-dockerhub-username
```
Images will be: `docker.io/your-dockerhub-username/budget-server:latest`

### GitHub Container Registry
```
Registry: ghcr.io
Username: your-github-username
Namespace: your-github-username
```
Images will be: `ghcr.io/your-github-username/budget-server:latest`

### Private Registry
```
Registry: registry.mycompany.com
Username: your-username
Namespace: mycompany/budget
```
Images will be: `registry.mycompany.com/mycompany/budget/budget-server:latest`

## Troubleshooting

### Docker Not Found
```
✗ Docker is not installed or not in PATH
```
**Solution**: Install Docker (Docker Engine/Docker Desktop) and ensure the `docker` command is in your PATH

### Login Failed
```
✗ Docker login failed
```
**Solution**: 
- Verify your credentials
- Check if you have access to the registry
- Run with `--configure-registry` to re-enter credentials

### Build Failed
```
✗ Failed to build Server
```
**Solution**: 
- Check Docker logs for specific errors
- Ensure all source files are present
- Verify Dockerfile paths are correct
- Check available disk space

### Permission Denied
```
denied: permission denied for resource
```
**Solution**: 
- Verify you have push permissions to the registry
- Check namespace/repository exists and you have access
- For Docker Hub, the repository must exist before first push

## CI/CD Integration

For automated builds in CI/CD pipelines, you can:

1. Store credentials in pipeline secrets
2. Create the config file programmatically:
```bash
cat > docker-registry-config.json <<EOF
{
  "Registry": "$DOCKER_REGISTRY",
  "Username": "$DOCKER_USERNAME",
  "Password": "$DOCKER_PASSWORD",
  "Namespace": "$DOCKER_NAMESPACE"
}
EOF
chmod 600 docker-registry-config.json
```

   Or skip storing the password in the file and export it instead:
```bash
export DOCKER_REGISTRY_PASSWORD="$DOCKER_PASSWORD"
```

3. Run the build:
```bash
./release-docker-images.sh --version "$BUILD_VERSION"
```

## Local Development

For local testing without pushing to registry:
```bash
./release-docker-images.sh --skip-push --version dev
```

Then run locally:
```bash
docker run -p 5153:5153 budget-server:dev
```

Note: The client is now embedded in the server image, so only the server container is needed.

## Versioning

Auto-generated versions have the shape `Year.Month.N` or `Year.Month.N.B`:

- **`N` — release number.** It only advances when you pass `--release` (`-Release` in PowerShell).
- **`B` — build number.** Regular builds (no flag) target the *upcoming* release number `N + 1`
  and append `B`, so the third component stays stable between releases.

| Invocation | Kind | Format / example |
|------------|------|------------------|
| `./release-docker-images.sh` | Regular build | `Year.Month.N.B` — e.g., `2026.12.1.1`, `2026.12.1.2` |
| `./release-docker-images.sh --release` | Release | `Year.Month.N` — e.g., `2026.12.1`, `2026.12.2` |

Both scripts derive the next version from the git tags plus the local `budget-server` image
tags for the current `Year.Month`:

1. `N` = the highest third component among existing 3-part `Year.Month.N` release tags
   (`0` if there are none yet).
2. Without `--release`, the script targets the upcoming release `N + 1` and takes
   `B` = the highest fourth component among existing `Year.Month.(N+1).B` tags (`0` if none);
   the version is `Year.Month.(N+1).(B+1)`.
3. With `--release`, the version is `Year.Month.(N+1)` — no build number.

Example timeline:

```bash
./release-docker-images.sh              # 2026.12.1.1  (regular build)
./release-docker-images.sh              # 2026.12.1.2  (regular build)
./release-docker-images.sh --release    # 2026.12.1    (release)
./release-docker-images.sh              # 2026.12.2.1  (regular build)
./release-docker-images.sh              # 2026.12.2.2  (regular build)
./release-docker-images.sh --release    # 2026.12.2    (release)
```

Whatever version is built also gets a git tag of the same name (created only if it does not
already exist). An explicit `--version` overrides the generated version verbatim and may use
any format, including 4-part versions (e.g., `--version 9.9.9.9`).

`--cleanup-old-images` recognizes both formats and keeps the most recent versions; a release
tag `Year.Month.N` counts as newer than all of its `Year.Month.N.B` build images.

## Version Stamping

Built images are stamped with the version being released via the Docker `VERSION` build arg,
which the Dockerfile exposes to the app as the `APP_VERSION` environment variable; the
version endpoint (`GET /api/v0.1/version`) serves it. This is why 4-part build versions
(e.g., `2026.12.8.1`) now display correctly in the client: GitVersion only understands
3-part tags and stays frozen on the last release tag, so it remains only the fallback for
local, unstamped builds.

## Support

For issues or questions about the release process, please refer to the project documentation or contact the development team.
