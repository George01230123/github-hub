# Stage 7 environment management implementation plan

Goal: real read-only machine runtime and local project dependency inspection in the existing five projects.
Architecture: Application owns records, conservative version evaluation, orchestration and ViewModel; Infrastructure discovers real executable files and performs bounded version probes and bounded static manifest reads; App owns review/file dialogs and WPF. No installer, download, restore or project script execution.
Spec: user's stage 7 request; existing environment navigation placeholder.

- [x] Runtime contracts and fixed tool catalog: Git, .NET SDK/runtime, Node, Python, Java, CMake, Docker CLI, PowerShell. Discover absolute EXE files, skip links and WindowsApps aliases, never execute cmd/bat/project scripts. Review concrete paths before UI probes.
- [x] Version probes in neutral working directory, sanitized environment, no shell, fixed arguments, 5-second timeout and 65536-character aggregate output bound; cancellation kills owned process tree and waits. Distinguish missing, failed, unrecognized and detected.
- [x] Static bounded root package.json, requirements.txt, global.json and up to 30 csproj files within depth 3. Inspect node_modules package metadata, .venv dist-info metadata and .NET assets/local NuGet package directory evidence; never invoke package managers. Unsupported declarations stay unknown.
- [x] Pure conservative numeric/AND/caret/tilde version evaluation; supported evidence is not a guarantee of build/runtime compatibility. Limit files, declarations, path traversal, XML entities and symlinks.
- [x] Environment screen: machine rows, local library selection or folder picker, dependency evidence and source paths, errors, cancel/retry and JSON report export. No database changes for volatile on-demand snapshots; preserve seven migrations.
- [x] Test validation, malformed manifests, constraints, missing tools and packages, limits, cancellation and unsafe paths; real local Windows probes; WPF layout; full Release build, tests, architecture and report. Publish separately as 0.9 without changing stage 6 packages.

Review focus: inherited startup-injection environment variables are removed; working directory never points into the inspected project; unsupported ranges are never shown as satisfied; cancellation drains processes; partial snapshots show their capture time and warning.

Verified: Release build 0 warnings/errors; local 281/281, including stage 7 37/37 and real machine 2/2; architecture and historical database preservation pass. No schema change or new migration required. Exact evidence and limitations are in docs/stage7-test-report.md.
