# Tyria Companion releases

Open [the release page](../website/index.html) locally. The site reads public GitHub releases in the browser. No token, player data or installer is stored on the site. If GitHub limits requests, the HTML links still point to GitHub Releases.

## Deployment

1. Review and merge the website directory and .do/app.yaml into main on boderoode/gw2-legendary-tracker. The site can be released independently of the desktop code.
2. Connect that repository to DigitalOcean App Platform and authenticate doctl locally. Check the target team, existing apps and pricing before creating resources.
3. For the first deployment only, run `doctl apps create --spec .do/app.yaml` from the repository root. The spec selects Amsterdam and enables deployment from main. Use the existing app for subsequent updates.
4. Open the assigned HTTPS address and check the installer, checksum file and release history. With JavaScript disabled, verify the static links still download the matching .exe directly.

## Desktop releases

Keep the project version, release notes and vX.Y.Z tag in sync with .github/workflows/release.yml. Never reuse an existing release tag. The site follows GitHub's latest stable release on reload. Confirm the installer name matches website/releases.js when changing packaging. Refresh the static history and preview notice when publishing a new version.

Run `node tests/release-site.test.cjs` to check the download filter without network access.
