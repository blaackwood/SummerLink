# Publishing releases and automatic website updates

The GitHub Pages workflow automatically refreshes the public website whenever a GitHub Release is published, including beta/prerelease publication. It also checks every 10 minutes, so assets uploaded after a release was already published are picked up automatically.

## Required release assets

Every public release intended for players must include both:

- A Windows installer whose name ends in `.exe` and contains `Setup` or `Installer`.
- An update package whose name ends in `.zip` and contains `Update`.

Both assets must have a GitHub SHA-256 digest. GitHub exposes this as the release asset `digest` field.

## What happens automatically

The Pages workflow listens for release publication events and also runs when website files are pushed to `main`. Before deployment it:

1. Queries the published releases and selects the newest one by publication date, including beta releases.
2. Finds the installer and update ZIP by their names.
3. Requires a valid SHA-256 digest for both assets.
4. Generates `website/release.json` in the deployment workspace.
5. Deploys the site with the version, file names, sizes, download URLs and hashes.

The generated manifest is a deployment artifact; it is not committed to the repository. Both the homepage and `downloads.html` read this manifest, so the version and download links stay in sync.

## Release checklist

1. Build and test the new installer and update ZIP.
2. Create a GitHub Release with a new version tag.
3. Upload both required assets.
4. Publish the release.

Publishing the release starts the website deployment automatically. If either asset or its SHA-256 digest is missing, the deployment fails rather than leaving stale download links online. Fix the release assets and publish/update the release to trigger another deployment.

No website HTML or JavaScript edits are needed for ordinary version updates.
