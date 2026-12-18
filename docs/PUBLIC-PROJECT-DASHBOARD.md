# Public project status dashboard

This document records the implementation of the PSI public status dashboard as a reusable reference for other repositories. It describes the current design, its data flow, deployment, limitations, and a repeatable adaptation process.

## 1. What the dashboard provides

The dashboard is a static, public, read-only web page that presents project progress and CI health in one place:

- Current development checkpoint and a short description of the work.
- The development branch being tracked and its latest commit SHA.
- Pull Request state.
- Recent GitHub Actions workflow runs for the exact current branch commit.
- Individual job results, including Ubuntu and Windows matrix jobs.
- Direct links to each workflow run, the repository, Actions, and the development PR.
- Automatic refresh every three minutes.

The page does not replace GitHub. GitHub remains the source of truth for code, pull requests, commits, workflow logs, and job details. The dashboard is a project-specific overview that makes those signals easier to understand without navigating GitHub manually.

## 2. PSI implementation

### Repository layout

The dashboard is intentionally separated from the PSI application code:

- `index.html` on the `public-dashboard` branch is the static website entry point.
- `docs/PUBLIC-PROJECT-DASHBOARD.md` on the development branch is this reusable implementation guide.
- `.github/workflows/build.yml` defines the CI workflow.
- `docs/CHECKPOINTS.md` is the source for the engineering checkpoint sequence.

The dashboard branch was created from the repository's default branch so the static site can be published independently of ongoing interpreter development. The development branch and its pull request remain separate. Publishing the dashboard does not require merging PSI development work into the default branch.

### Technology

The current page uses:

- Plain HTML for the page structure.
- CSS for responsive layout, status indicators, cards, and visual styling.
- Browser JavaScript and the public GitHub REST API for live status data.
- GitHub Pages for static hosting.

There is no frontend framework, build step, backend service, database, API key, personal access token, or user sign-in in this implementation. Anyone can view the public page. The page only reads public repository metadata and workflow information.

### GitHub API data flow

The browser makes read-only requests to these public endpoints:

1. `GET /repos/{owner}/{repo}/commits/{branch}` — resolves the current branch head and commit date.
2. `GET /repos/{owner}/{repo}/pulls/{number}` — reads the pull request's open/closed/merged state.
3. `GET /repos/{owner}/{repo}/actions/runs?branch={branch}&per_page=12` — retrieves recent workflow runs for the tracked branch.
4. `GET /repos/{owner}/{repo}/actions/runs/{run_id}/jobs?per_page=30` — retrieves individual job status for each displayed run.

The implementation uses `Promise.all` for the branch commit, pull request, and workflow-run requests. Job details are then fetched for the recent matching runs.

### Critical rule: match runs to the current commit

A branch can have older successful runs and a newer commit that has not been tested yet. Showing the last green run without checking its SHA can falsely suggest that the current code passed.

The PSI dashboard therefore:

1. Reads the current branch commit SHA.
2. Reads recent workflow runs for the tracked branch.
3. Keeps only runs whose `head_sha` exactly equals the current branch SHA.
4. Displays each matching run's individual job results.
5. Shows a waiting state if no workflow run exists for that exact SHA.

This exact-SHA check is a core reliability feature and should be preserved when reusing the dashboard. Never present an older successful run as proof that a newer commit passed.

The dashboard distinguishes workflow states:
- Queued or running: validation is still in progress.
- Completed with success: passed.
- Completed with failure or another conclusion: show the actual conclusion.
- No run for current SHA: waiting for Actions; do not infer success.

### CI matrix

PSI's current workflow uses a GitHub Actions matrix with:

- `ubuntu-latest`
- `windows-latest`

Each workflow run has separate job results for both platforms. The dashboard retrieves the jobs endpoint so it can show the operating-system-specific outcomes instead of relying only on the overall workflow conclusion.

The current workflow also runs the .NET test project, scans the local PowerShell environment, verifies the generated catalog, and uploads the catalog artifact.

## 3. Publishing with GitHub Pages

The dashboard is a static website and can be published directly from a repository branch.

For the PSI repository:

1. Open the repository's **Settings → Pages** page.
2. Under **Build and deployment**, set Source to **Deploy from a branch**.
3. Select branch `public-dashboard`.
4. Select folder `/(root)`.
5. Save and wait for the Pages deployment to finish.

The published site URL follows this pattern:

`https://{owner}.github.io/{repository}/`

For PSI:

`https://sosaramosalexis.github.io/PowerShell-Interpreter-PSI-/`

A README link does not activate GitHub Pages by itself. The Pages source branch and folder must be configured, and the deployment must complete before the URL becomes available.

## 4. Reuse this design in another project

The design is intentionally portable. For another public repository:

1. Create a dedicated branch such as `public-dashboard` from the default branch.
2. Add a root-level `index.html` containing the static dashboard.
3. Replace the repository owner, repository name, tracked branch, pull request number, and workflow-specific labels.
4. Update the current checkpoint title and summary, or load that metadata from a small public JSON status file if the project needs more frequent updates.
5. Keep the exact-SHA filtering logic.
6. Fetch each run's jobs and display the platform-specific job names and conclusions.
7. Add links to the repository, Actions, relevant pull request, and project documentation.
8. Enable GitHub Pages from the dashboard branch root.
9. Add the published URL to the project's README.
10. Test the page with a passing run, a failing run, an in-progress run, and a commit that has no Actions run yet.

For a different CI matrix, change the labels shown by the dashboard to match the real job names (for example Linux, Windows, macOS, or multiple runtime versions). Do not hard-code a claim that a platform passed unless the corresponding job result confirms it.

## 5. Project-specific metadata: static versus live

Not every dashboard field has the same source:

| Dashboard field | Source | Update behavior |
| --- | --- | --- |
| Branch head SHA and commit date | GitHub commits API | Live on refresh |
| Pull request state | GitHub pull requests API | Live on refresh |
| Workflow runs | GitHub Actions API | Live on refresh |
| Per-platform job outcomes | GitHub Actions jobs API | Live on refresh |
| Current checkpoint number and description | Current page markup | Updated when project milestone changes |
| Safety notes and project-specific architecture | Current page markup | Updated when project scope changes |

In the current PSI version, the checkpoint number and narrative are intentionally maintained in the HTML. The Actions state, branch SHA, PR state, and job results are fetched live. For a larger project, a small version-controlled `status.json` file can hold checkpoint number, phase, owner, short summary, and milestone links. The dashboard can fetch that file from the same public repository while continuing to fetch CI status directly from GitHub.

A status manifest should describe project progress; it must not override or fabricate GitHub job conclusions.

## 6. Security, privacy, and reliability

- Keep the dashboard read-only. Do not add token-based write operations to a public page.
- Never embed personal access tokens, app secrets, credentials, or private tenant data in HTML or JavaScript.
- Public API access works only for public repository data. Private repositories require a different authenticated architecture and must not expose credentials to visitors.
- Treat API errors, rate limits, missing workflow runs, and unavailable job details as unknown/unavailable—not as a pass.
- Escape API-provided strings before inserting them into HTML.
- Use exact branch and commit identifiers; do not assume the newest run belongs to the current branch head.
- Keep direct links to GitHub so a viewer can inspect authoritative logs and details.
- A static page is an overview, not a replacement for branch protection, required checks, code review, or release controls.

The PSI project also preserves its own runtime safety boundary: the dashboard reports development and CI status; it does not enable PowerShell execution or change authorization policy.

## 7. Operational links

- [PSI public dashboard](https://sosaramosalexis.github.io/PowerShell-Interpreter-PSI-/)
- [Dashboard source file](https://github.com/sosaramosalexis/PowerShell-Interpreter-PSI-/blob/public-dashboard/index.html)
- [All PSI GitHub Actions](https://github.com/sosaramosalexis/PowerShell-Interpreter-PSI-/actions)
- [PSI development pull request #1](https://github.com/sosaramosalexis/PowerShell-Interpreter-PSI-/pull/1)
- [GitHub Pages settings](https://github.com/sosaramosalexis/PowerShell-Interpreter-PSI-/settings/pages)

## 8. Future improvements

Possible extensions that retain the static, low-maintenance approach:

- Move checkpoint metadata into a version-controlled JSON manifest.
- Display release tags and latest published version.
- Show test counts or artifact links when the workflow reliably exposes them.
- Track more than one branch or pull request.
- Add a timeline of completed milestones.
- Add a deployment status section if the project deploys a real application.
- Add a short project roadmap with links to issues or milestone records.

Add these only when they provide reliable information. The guiding principle is to make project state understandable at a glance without duplicating GitHub's source-of-truth data or implying that unverified work has passed.
