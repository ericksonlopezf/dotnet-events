# CI/CD, Build & Quality Assurance Pipeline

This document provides comprehensive technical documentation for continuous integration, continuous delivery, automated testing, quality gates, and supply chain security in `EricksonLopez.Events`.

---

## 1. Pipeline Architecture & Workflow Topology

The CI/CD subsystem is built on GitHub Actions and coordinates 11 dedicated workflows to enforce quality gates, prevent regressions, and ensure cryptographic supply chain security:

```mermaid
flowchart TD
    subgraph TriggerEvents["Trigger Events"]
        PR["Pull Request (main, develop)"]
        PushMain["Push to main / develop"]
        Tag["Git Tag (v*.*.*)"]
        CronNightly["Schedule: Nightly (02:00 UTC)"]
        CronWeekly["Schedule: Weekly (Sun 02:00, Mon 03:00/04:00 UTC)"]
    end

    subgraph CIWorkflows["Continuous Integration"]
        CI["CI Orchestrator (ci.yml)"]
        BuildTest["Build & Test Matrix (dotnet-build-test.yml)"]
        AotSmoke["Native AOT Smoke (aot-smoke-test.yml)"]
        BenchGate["Benchmark Gate (benchmark-regression-gate.yml)"]
        Compliance["Repo Compliance (repo-compliance.yml)"]

        PR --> CI
        PushMain --> CI
        CI --> BuildTest
        CI --> AotSmoke
        PR --> BenchGate
        PushMain --> Compliance
    end

    subgraph DeepValidation["Deep Quality & Performance Validation"]
        Nightly["Nightly Deep Validation (nightly.yml)"]
        WeeklyBench["Weekly Deep Benchmarks (weekly-benchmarks.yml)"]
        Mutation["Stryker Mutation Testing (mutation-testing.yml)"]

        CronNightly --> Nightly
        CronWeekly --> WeeklyBench
        CronWeekly --> Mutation
    end

    subgraph ReleasePipeline["Release & Delivery"]
        RP["Release Please (release-please.yml)"]
        Pub["Publish Workflow (publish.yml)"]
        
        PushMain --> RP
        RP -->|Release Created| Pub
        Tag --> Pub
    end

    subgraph PublishSteps["Publish Execution (publish.yml)"]
        MutCheck["Validate Mutation Gate (verify-mutation-gate.js)"]
        BuildRel["dotnet build -c Release + SNK"]
        RunTests["dotnet test + Coverage"]
        PackNupkg["dotnet pack (7 Packages)"]
        Sigstore["Sigstore SLSA Provenance Attestation"]
        NugetOIDC["NuGet.org Push via OIDC (Zero API Keys)"]
        GHRel["GitHub Release & Artifact Upload"]

        Pub --> MutCheck --> BuildRel --> RunTests --> PackNupkg --> Sigstore --> NugetOIDC --> GHRel
    end
```

---

## 2. GitHub Actions Workflow Inventory

| Workflow File | Name | Triggers | Runners | Key Responsibilities & Outputs |
|---|---|---|---|---|
| [`.github/workflows/ci.yml`](../.github/workflows/ci.yml) | CI Orchestrator | `push` (`main`, `develop`), `pull_request` (`main`, `develop`) | `ubuntu-latest` | Orchestrates reusable workflows `dotnet-build-test.yml` and `aot-smoke-test.yml`. |
| [`.github/workflows/dotnet-build-test.yml`](../.github/workflows/dotnet-build-test.yml) | Build & Test Matrix | `workflow_call` | `ubuntu-latest` | Strict build (`TreatWarningsAsErrors`), runs all `686` automated test methods (`628` `[Fact]`, `38` `[Theory]`, `20` `[Property]`) across `16` test projects + `AotSmokeTest`, collects coverage, uploads to Codecov and SonarCloud. |
| [`.github/workflows/aot-smoke-test.yml`](../.github/workflows/aot-smoke-test.yml) | Native AOT Smoke Test | `workflow_call`, `workflow_dispatch` | `ubuntu-latest` | Compiles and executes standalone native binary (`PublishAot=true`) on `linux-x64` verifying zero trimming or reflection warnings. |
| [`.github/workflows/benchmark-regression-gate.yml`](../.github/workflows/benchmark-regression-gate.yml) | Benchmark Regression Gate | `pull_request` (`main`, `develop` on `src/**`, `benchmarks/**`), `workflow_dispatch` | `ubuntu-latest` | Executes [`scripts/verify-benchmark-gate.ps1`](../scripts/verify-benchmark-gate.ps1) to enforce 0 B heap allocation and $\le 5\%$ latency degradation. |
| [`.github/workflows/benchmarks.yml`](../.github/workflows/benchmarks.yml) | Benchmarks Baseline Capture | `push` tags (`v*`), `workflow_dispatch` | `ubuntu-latest` | Runs short BenchmarkDotNet benchmarks on .NET 10, commits markdown results to `benchmarks/results/`. |
| [`.github/workflows/weekly-benchmarks.yml`](../.github/workflows/weekly-benchmarks.yml) | Weekly Deep Benchmarks | `schedule` (`0 2 * * 0` - Sun 02:00 UTC), `workflow_dispatch` | `ubuntu-latest` | Runs statistically rigorous Default Job benchmarks on .NET 10; updates baseline results. |
| [`.github/workflows/mutation-testing.yml`](../.github/workflows/mutation-testing.yml) | Mutation Testing (Stryker) | `push`/`pull_request` (`main` on `src/**`, `tests/**`, `stryker-*.json`), `schedule` (`0 4 * * 1`), `workflow_call`, `workflow_dispatch` | `ubuntu-latest` | Matrix job running Stryker across 7 modular configuration files with a break threshold of 95%. |
| [`.github/workflows/nightly.yml`](../.github/workflows/nightly.yml) | Nightly Deep Validation | `schedule` (`0 2 * * *` - Daily 02:00 UTC), `workflow_dispatch` | `ubuntu-latest`, `windows-latest` | Deep end-to-end restore, build, test with coverage, pack, and cross-platform Native AOT binary compilation and execution (`win-x64` & `linux-x64`). |
| [`.github/workflows/publish.yml`](../.github/workflows/publish.yml) | Publish to NuGet & GitHub | `push` tags (`v*.*.*`), `workflow_dispatch` | `ubuntu-latest` | Validates mutation gate, packs 7 packages, signs via `SNK_KEY`, generates Sigstore SLSA attestation, pushes via OIDC. |
| [`.github/workflows/release-please.yml`](../.github/workflows/release-please.yml) | Release Please | `push` (`main`) | `ubuntu-latest` | Evaluates conventional commits (`skip-changelog: true`), manages release PRs, generates GitHub release tags, and dispatches `publish.yml`. |
| [`.github/workflows/repo-compliance.yml`](../.github/workflows/repo-compliance.yml) | Repo Compliance & Quality Gate | `push` (`main`), `pull_request` (`main`), `workflow_dispatch` | `ubuntu-latest` | Executes [`scripts/verify-compliance.ps1`](../scripts/verify-compliance.ps1) to audit architecture rules, single-type-per-file, package integrity, build, test, and pack. |

---

## 3. Automated Dependency Updates (Dependabot)

Configured via [`.github/dependabot.yml`](../.github/dependabot.yml):

* **Ecosystems Monitored:**
  1. `nuget`: Scans root Directory Packages and project files. Runs **weekly on Mondays at 03:00 UTC** (limit: 10 PRs).
     - Group `microsoft-extensions`: Groups `Microsoft.Extensions.*`.
     - Group `roslyn`: Groups `Microsoft.CodeAnalysis.*`.
     - Group `opentelemetry`: Groups `OpenTelemetry*`.
     - Group `test-dependencies`: Groups `xunit*`, `AwesomeAssertions*`, `NSubstitute*`, `FsCheck*`, `coverlet.*`, `Microsoft.NET.Test.Sdk`.
  2. `github-actions`: Scans `.github/workflows/`. Runs **weekly on Mondays at 03:00 UTC** (limit: 5 PRs).

---

## 4. Secrets & Environment Configuration

| Secret Name | Consumed In | Purpose | Mandatory? |
|---|---|---|:---:|
| `SNK_KEY` | `dotnet-build-test.yml`, `aot-smoke-test.yml`, `benchmark-regression-gate.yml`, `benchmarks.yml`, `weekly-benchmarks.yml`, `publish.yml` | Base64-encoded Strong Name Key synced with repository-root `EricksonLopez.snk` (`PublicSign=false`, `PublicKeyToken=f3a287785b2818a1`) for full assembly signing. | Yes (for publish) |
| `CODECOV_TOKEN` | `dotnet-build-test.yml`, `publish.yml` | Authentication token for uploading Coverlet coverage reports to Codecov. | Recommended |
| `SONAR_TOKEN` | `dotnet-build-test.yml` | Authentication token for SonarCloud static analysis. | Optional |
| `RELEASE_PLEASE_TOKEN` | `release-please.yml` | Optional PAT token for Release Please (falls back to `GITHUB_TOKEN`). | Optional |
| `GITHUB_TOKEN` | `dotnet-build-test.yml`, `mutation-testing.yml`, `release-please.yml` | Built-in GitHub Actions token used for commit statuses, SonarCloud PR context, releases, and workflow dispatch. | Automatic |
| *None (OIDC)* | `publish.yml` | NuGet Trusted Publishing uses OpenID Connect short-lived tokens via `NuGet/login@8d196754b4036150537f80ac539e15c2f1028841` (`v1.2.0`). | **Zero static keys** |

---

## 5. DevSecOps Quality Gates Matrix

| Gate | Verification Mechanism | Threshold | Action on Failure |
|---|---|---|---|
| **Gate 1: Compilation & Diagnostics** | `dotnet build -c Release` (`TreatWarningsAsErrors=true`, `LangVersion=14.0`, `AnalysisLevel=10.0-recommended`, `ImplicitUsings=disable`, SDK pinned via `global.json` `10.0.100`) | 0 warnings, 0 errors, full XML doc coverage (`CS1591`) | Blocks PR |
| **Gate 2: Unit & Integration Tests** | `dotnet test -c Release` across all `16` test projects (`+ 1 AotSmokeTest`) | 100% passing (`686` test methods: `628` `[Fact]`, `38` `[Theory]`, `20` `[Property]`) | Blocks PR |
| **Gate 3: Code Coverage** | Coverlet XPlat Coverage + Codecov | $\ge 99\%$ project, $\ge 90\%$ patch | Blocks PR |
| **Gate 4: Static Code Analysis** | Roslyn Analyzers (`AnalysisLevel=10.0-recommended`) + SonarCloud | Quality Gate A, 0 vulnerabilities | Blocks PR |
| **Gate 5: Native AOT Smoke Test** | `dotnet publish -p:PublishAot=true` + binary execution | 0 IL2026/IL3050 warnings, exit code 0 | Blocks PR |
| **Gate 6: Benchmark Regression Gate** | `verify-benchmark-gate.ps1` | 0 B heap alloc invariant, $\le 5\%$ latency regression | Blocks PR |
| **Gate 7: Stryker Mutation Testing** | Stryker.NET across 7 modular package configs | Break at 95% (target $\ge 98\%$) | Blocks Release |
| **Gate 8: Supply Chain Security** | Sigstore provenance attestation + Strong Name signing | Cryptographic signatures verified, SLSA Level 2/3 | Blocks Release |

