# Releasing

How to release the three packages: `BeaconAttraction` on NuGet, `beacon-attraction` on PyPI and
on crates.io. Written for 0.1.0, the first release, and kept for every release after it.

## Decisions

- **One version for the three packages,** and one tag, `vX.Y.Z`: they implement one
  specification and pass one conformance suite. The version is in four files, which CI checks
  agree (`repository.yml`, "One version everywhere"):
  `dotnet/src/BeaconAttraction/BeaconAttraction.csproj`, `python/pyproject.toml`,
  `rust/Cargo.toml` and `CITATION.cff`. `python3 tools/release/versions.py X.Y.Z` sets all
  four.
- **Published by hand,** from the author's machine, with a token per registry. A workflow that
  publishes on a tag, with the registries' trusted publishing and no tokens, can replace this
  later.
- **The notes of a release are its GitHub release.** A `CHANGELOG.md` can start when there is a
  previous release to compare with.
- **A published version is permanent.** No registry lets a version number be uploaded twice:
  NuGet can unlist a version, PyPI and crates.io can yank one, but the number stays used. A
  mistake is fixed with the next patch version, so every check below comes before the first
  upload.

## Once: accounts and tokens

Each registry needs an account with two-factor sign-in, and an API token. Keep the tokens in a
password manager, never in the repository.

- **NuGet** (nuget.org, signs in with a Microsoft account): your name → API Keys → Create. Key
  name `beacon-attraction`, scope "Push new packages and package versions", glob pattern
  `BeaconAttraction`, an expiry of a year.
- **PyPI** (pypi.org): register, then turn on two-factor authentication, which PyPI requires to
  upload. Account settings → API tokens → Add API token. A token can be limited to one project
  only once the project exists: the first is for the whole account; after 0.1.0, replace it with
  one limited to `beacon-attraction`.
- **crates.io** (signs in with GitHub): Account Settings → set and verify an email, which
  crates.io requires to publish → API Tokens → New Token, with the scopes `publish-new` and
  `publish-update`, and the crate pattern `beacon-attraction`. Then, in a terminal,
  `cargo login` and paste the token: Cargo keeps it for `cargo publish`.

## Before the release

From the repository root, on main, up to date with GitHub:

1. **Main is green:** the five workflows passed on its last commit (the Actions tab).
2. **The version,** when it is not already set: `python3 tools/release/versions.py X.Y.Z`, then
   refresh the lock files that record it: `uv lock` in `python/`, `cargo check` in `rust/` and in
   `web/engine/`.
3. **The citation:** in `CITATION.cff`, the line `date-released: YYYY-MM-DD`, after `version:`,
   with the day of the release (added at the first release, updated at each one).
4. **First release only:** remove the "not on NuGet / PyPI / crates.io yet" notes from
   `dotnet/README.md`, `python/README.md`, `rust/README.md` and the repository's `README.md`.
5. **C#, the public API:** move every line of `PublicAPI.Unshipped.txt` but the first,
   `#nullable enable`, to the end of `PublicAPI.Shipped.txt` (`dotnet/src/BeaconAttraction/`).
   From then on, those members are released (`docs/CSHARP-API.md`, "Public API").
6. **Rust, from the second release on:** check that no change breaks the last release,
   `cargo semver-checks` in `rust/` (install it once: `cargo install cargo-semver-checks
   --locked`). A breaking change needs a new major version, or, while the version is 0.x, a new
   minor one.
7. **Rust, first release only:** remove `publish = false` from `rust/Cargo.toml`.
8. **Commit** ("Release X.Y.Z"), **push**, and wait until the five workflows are green on it.
9. **Dry runs,** each of which builds what will be uploaded, without uploading:
   - `dotnet pack dotnet/src/BeaconAttraction --configuration Release --output artifacts`:
     `artifacts/` gets `BeaconAttraction.X.Y.Z.nupkg` and its symbols, `.snupkg`.
   - In `python/`: `rm -rf dist && uv build`. `dist/` gets the wheel and the source archive.
   - In `rust/`: `cargo publish --dry-run`. Its warnings that the tests and the benchmarks are
     ignored are expected: the crate holds the library only (`include` in `Cargo.toml`). The dry
     run does not check what only crates.io checks: at most five `keywords`, each fewer than 20
     characters, starting with a letter, of letters, digits, `-` and `_`; and `categories` from
     crates.io's list. 0.1.0 was refused once for a keyword of 22 characters.

## The release

1. **NuGet:**
   ```sh
   dotnet nuget push artifacts/BeaconAttraction.X.Y.Z.nupkg --api-key NUGET_KEY --source https://api.nuget.org/v3/index.json
   ```
   The symbols package beside it goes up with it. NuGet validates and indexes a new version for a
   few minutes before it shows.
2. **PyPI,** from `python/`:
   ```sh
   uv publish --token PYPI_TOKEN
   ```
   To rehearse first on TestPyPI, a separate registry with its own account and token:
   `uv publish --publish-url https://test.pypi.org/legacy/ --token TESTPYPI_TOKEN`.
3. **crates.io,** from `rust/`: `cargo publish`.
   A refused upload publishes nothing: fix the cause, commit, push, and run the upload again.
4. **The tag,** on the commit the last package was published from (the release commit, or the
   fix after it):
   ```sh
   git tag -a vX.Y.Z -m "X.Y.Z"
   git push origin vX.Y.Z
   ```
5. **The GitHub release:** the repository's Releases → Draft a new release → choose the tag →
   title `X.Y.Z` → "Generate release notes", then write above them, in a few lines, what the
   release brings → Publish release.

## After the release

- **Install each package in a new, empty project,** from the registry, and run its README's
  example: `dotnet new console` and `dotnet add package BeaconAttraction`; a new virtual
  environment and `pip install beacon-attraction`; `cargo new` and
  `cargo add beacon-attraction`.
- **First release only:** add the registries' version badges to the READMEs, and replace the
  PyPI token with one limited to the project.
- **Work goes on at the same version** in the four files, until the next release sets the next
  one. New C# public members go into `PublicAPI.Unshipped.txt` as before.
