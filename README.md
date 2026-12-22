# PhotoGalleries

A modern photo gallery platform showcasing photography from [londonbikers.com](https://londonbikers.com). Built with ASP.NET Core, this application provides a fast, secure, and feature-rich experience for photographers and viewers alike.

**Live Site:** [photos.londonbikers.com](https://photos.londonbikers.com)

## Tech Stack

- **ASP.NET Core 10.0** - Modern web framework with MVC pattern
- **Azure Cosmos DB** - NoSQL database for scalable data storage
- **Azure Blob Storage** - Photo storage with CDN integration
- **Azure CDN** - Global content delivery for fast image loading
- **ImageFlow** - High-performance dynamic image resizing ([imageflow.io](https://www.imageflow.io))
- **OpenID Connect** - Federated authentication with IdentityServer
- **GitHub Actions** - Automated CI/CD deployment to VPS servers

## Features

### User Features
- Browse photo galleries organized by category
- View high-quality photos with dynamic resizing for optimal performance
- See detailed photo metadata (camera settings, EXIF data)
- Browse photos by tags (extracted from metadata)
- Comment on individual photos and galleries
- Fast, responsive design

### Admin Features
- Create and manage galleries
- Organize galleries into categories
- Upload and manage photos
- Automatic metadata extraction
- Tag management
- HTML content support with sanitization

### Security
- OpenID Connect authentication
- HTML sanitization to prevent XSS attacks
- File signature validation for uploads
- Secure authorization for private galleries
- Rate limiting and resource exhaustion protection

## Architecture

The application follows a clean architecture pattern:

- **LB.PhotoGalleries** - ASP.NET Core MVC web application
- **LB.PhotoGalleries.Application** - Business logic and services
- **LB.PhotoGalleries.Models** - Domain models and entities
- **LB.PhotoGalleries.Shared** - Shared utilities and helpers
- **LB.PhotoGalleries.Worker** - Background processing for image operations

## Development

### Dev container (recommended)

The repo includes a [dev container](https://containers.dev) (`.devcontainer/`) that provides .NET 10 SDK, PowerShell, the GitHub and Azure CLIs, Node, headless Chromium and the C# tooling on Ubuntu 24.04. (The VPS runs Ubuntu 22.04.) There are no emulators: the container talks to the shared dev Cosmos DB and Storage account.

1. Install Docker Desktop and the VS Code **Dev Containers** extension.
2. Open the repo in VS Code and run **Dev Containers: Reopen in Container**.
   For faster file I/O on Windows, use **Dev Containers: Clone Repository in Container Volume** instead.
3. Load secrets once (they're kept in a Docker volume, so they survive container rebuilds):
   ```bash
   pwsh ./Add-Secrets.ps1 -SourceFile /path/to/web-secrets.json -Project Web
   pwsh ./Add-Secrets.ps1 -SourceFile /path/to/worker-secrets.json -Project Worker
   ```
   Make sure any path settings (e.g. `ImageFlow:DiskCachePath`, `Logging:Path`) are Linux paths.
4. Use the **.NET Core Launch (web)** or **.NET Core Launch (Worker)** debug configurations. The site is forwarded to `https://localhost:44343`. The container's dev certificate isn't trusted by your host browser, so expect a certificate warning the first time.
5. To check pages visually from inside the container (e.g. how images and watermarks render on high-DPI screens), screenshot the running site with headless Chromium. `--force-device-scale-factor=2` simulates a Retina/phone screen:
   ```bash
   chrome=$(find "$PLAYWRIGHT_BROWSERS_PATH" -name chrome-headless-shell -type f | head -1)
   "$chrome" --no-sandbox --ignore-certificate-errors --force-device-scale-factor=2 --window-size=1600,1000 \
     --virtual-time-budget=15000 --screenshot=page.png "https://localhost:44343/i/<galleryId>/<imageId>/x"
   ```
   Use `--dump-dom` instead of `--screenshot` to see the rendered HTML; the page's `console.log` output goes to stderr.
6. To check data in the dev, test or prod database, run read-only queries with `tools/cosmos-query.py`. It uses the Cosmos account's read-only key, so it can't change anything:
   ```bash
   ~/.venvs/cosmos/bin/python tools/cosmos-query.py prod "SELECT VALUE COUNT(1) FROM c WHERE c.Active = true"
   ~/.venvs/cosmos/bin/python tools/cosmos-query.py dev --container Images "SELECT TOP 5 i.id, i.Views FROM i ORDER BY i.Views DESC"
   ```
   It needs an Azure CLI sign-in, which is kept across container rebuilds. Device code sign-in is blocked in our tenant, so run `BROWSER=echo az login`, open the printed URL in your browser and sign in. The browser then lands on a `localhost` address that VS Code forwards back to the container. If that page fails to load, forward the port it names in the **Ports** panel and refresh the page.

### Prerequisites (without the dev container)
- .NET 10.0 SDK
- Access to the dev Cosmos DB and Azure Storage account

### Getting Started

```bash
# Clone the repository
git clone https://github.com/londonbikers/PhotoGalleries.git
cd PhotoGalleries

# Restore dependencies
dotnet restore

# Run the application
cd LB.PhotoGalleries
dotnet run
```

### Configuration

Secrets are supplied via `dotnet user-secrets`. `Add-Secrets.ps1` flattens a JSON file into user-secrets for the Web or Worker project. The keys the app reads include:

```json
{
  "CosmosDB": { "Uri": "...", "PrimaryKey": "...", "DatabaseName": "PhotoGalleries" },
  "Storage": { "ConnectionString": "..." },
  "Authentication": { "Authority": "...", "ClientId": "...", "ClientSecret": "...", "CloseSiteToThePublic": "false" }
}
```

See `LB.PhotoGalleries.Worker/appsettings.json` for the Worker's full set.

## Deployment

The application uses GitHub Actions for automated deployment:

- **TEST**: `TEST Deploy Web` runs automatically on push to `master`
- **PROD**: `PROD Deploy Web`, run manually

Both environments are hosted on VPS servers running Ubuntu 22.04 with the ASP.NET Core 10.0 runtime from the Ubuntu .NET backports feed (`ppa:dotnet/backports`). Microsoft no longer publishes .NET to its own Ubuntu package repository.

The **Worker** runs on a separate VPS under supervisor (`lb_photos_worker_staging` for TEST, `lb_photos_worker_production` for PROD; the server still uses the older "staging" name), each reading its own `appsettings.<Environment>.json` from its folder under `/opt/lb-photos-worker/`:

- **TEST**: `TEST Deploy Worker` runs automatically on push to `master` when the Worker, Models or Shared projects change
- **PROD**: `PROD Deploy Worker`, run manually

Both build a linux-x64 publish and rsync it over SSH as `lbp_deploy`, leaving the server's `appsettings*.json` and `logs/` untouched.

## URL Structure

| Path | Description |
|---|---|
| `/` | Random popular photo, introduction, on this day, most viewed photos, years and featured galleries |
| `/y/{year}` | Galleries from one year |
| `/categories` | List of all categories |
| `/categories/{name}` | Category detail page with galleries |
| `/galleries/{id}/{name}` | Gallery detail with photos |
| `/admin` | Admin dashboard |
| `/admin/categories` | Manage categories |
| `/admin/galleries` | Manage galleries |
| `/admin/galleries/{id}` | Edit gallery |
| `/admin/tags` | Tags in use and how many photos have each. Rename, merge and delete them |
| `/admin/tags/untagged` | Galleries with photos that have no tags |

## Contributing

This is a private project for londonbikers.com, but we welcome bug reports and feature suggestions via GitHub Issues.

## License

All rights reserved. This code is proprietary to londonbikers.com.
