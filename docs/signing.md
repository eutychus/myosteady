# Code signing plan

**Status for v0.1.0:** direct-download builds are **unsigned**. Microsoft Store MSIX packages, when submitted later, are re-signed by Microsoft and do not need a purchased certificate. This document is the plan for signing direct-download artifacts after the alpha. No signing credentials or certificate profiles exist in the repository or workflows today.

## Why signing matters here

Myosteady installs a global low-level mouse hook and injects synthetic mouse input. That combination is legitimately sensitive, and unsigned builds trigger SmartScreen warnings and are more likely to be quarantined during updates. Signing every shipped PE with a consistent identity:

- lets users verify the publisher and file integrity,
- reduces (but does not instantly eliminate, except for Store MSIX) SmartScreen friction,
- lets Velopack updates verify the new binaries,
- and is required for the Store MSI/EXE path (the planned Store path is MSIX, which the Store re-signs).

## Options (verify pricing/eligibility before buying; checked December 2026)

| Option | Cost / eligibility | Publisher shown | CI fit | Notes |
|---|---|---|---|---|
| **Microsoft Store MSIX** | Free individual registration (as of 2026 research); Store re-signs | Your reserved publisher identity after Store certification | MakeAppx + Store submission | No certificate purchase. Store hosts updates. Acceptance of a full-trust hook app is a certification judgment. |
| **SignPath Foundation** | Free for qualifying OSS; OSI license, active project, public signing policy/privacy, MFA, manual approval per release | SignPath Foundation (not your name) | Managed pipeline integration | Good first option for a pure OSS project; every release needs manual approval and the publisher is the foundation. |
| **Azure Artifact Signing (formerly Trusted Signing) Basic** | ~$9.99/month per account, 5,000 signatures/month; paid Azure subscription; public-trust individuals in US/Canada, or eligible organizations with 3+ years tax history | Your validated legal identity | Good GitHub Actions/OIDC fit; short-lived certificates | Identity validation required; no hardware token. Newer Velopack CLI releases integrate it; verify options in the pinned `vpk --help` or use SignTool. |
| **OV certificate (cloud HSM)** | ~$150–300+/year | Your organization | Good with cloud HSM + SignTool | Since 2023 private keys must be HSM/hardware-backed. |
| **EV certificate** | $400+/year | Your organization | Hardware/HSM overhead | EV no longer bypasses SmartScreen since 2024; only worth it for procurement requirements. Not recommended for reputation alone. |
| **Self-signed / unsigned** | Free | Untrusted | N/A | Development only. Users see strong warnings/blocks; never distribute releases this way beyond the clearly labeled unsigned alpha. |

Microsoft’s current [code signing options](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/code-signing-options) and [SmartScreen reputation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation) pages are the source of truth; pricing and eligibility change. Velopack’s [signing docs](https://docs.velopack.io/packaging/signing) describe how `vpk` passes signing options.

## What must be signed

Every PE that ships or executes:

- `Myosteady.exe` and the app’s managed/native `.dll` payload as required by the signer,
- the Velopack updater/installer stubs (`Update.exe` / stub executables created by `vpk pack`) and the final `Setup.exe`,
- any `.nupkg` payload executables (inside the packages),
- optional MSI/MSIX bundles if they are ever sideloaded outside the Store.

Use RFC 3161 timestamping (`http://timestamp.acs.microsoft.com` or the CA’s endpoint) so signatures stay valid after the short-lived certificate expires. Do not obfuscate or pack binaries; clear version/company/product metadata is already set in `Directory.Build.props` and `Myosteady.App.csproj`.

## Future Velopack + signing workflow

`vpk pack` can sign app files and generated stubs on Windows. The exact flag depends on the `vpk` version:

- Newer Velopack CLI releases support Azure Artifact Signing directly (for example `--azureTrustedSignFile <metadata.json>`). Our v0.1.0 pin is `vpk 1.2.161`; **check `vpk pack --help` for the pinned version before switching**. If direct Azure support is absent, either upgrade `vpk` and the `Velopack` NuGet package together, or use `--signParams`/`--signTemplate` to call SignTool with a cloud key.
- SignPath integrations need a manual approval step and may require signing the final `Setup.exe`/updater stubs **after** `vpk pack` creates them. Research found a real case where payload files were signed but the generated `Setup.exe` was not.

Planned release-workflow insertion point (do not enable until the identity is ready):

1. Create a protected GitHub Environment named `release` with required reviewers. Put signing configuration (tenant/client/subscription IDs, certificate profile name, publisher name) in environment variables — **not** secrets when using OIDC.
2. Give only the release job `id-token: write` and the minimum signer role. Use a federated credential restricted to `repo:eutychus/myosteady:environment:release` (or the immutable owner/repo/ID subject for repositories created after 15 July 2026).
3. Build/publish, pack with signing enabled, or run a second signing round on `Setup.exe`/updater stubs as required by the chosen provider.
4. Add a verification step **before** creating/uploading the draft release:
   ```powershell
   $files = Get-ChildItem artifacts/releases, artifacts/publish -Include *.exe,*.dll -Recurse
   foreach ($file in $files) {
     $sig = Get-AuthenticodeSignature $file.FullName
     if ($sig.Status -ne 'Valid' -or -not $sig.TimeStamperCertificate) {
       throw "Unsigned or untimestamped binary: $($file.FullName) ($($sig.Status))"
     }
   }
   ```
   Adjust the filter to the final asset set; fail closed. Also inspect the signed `Setup.exe` after packing, not only the publish directory.
5. Upload the verified draft, check assets/hashes, then publish. Keep the same publisher identity across every release so SmartScreen reputation can accumulate.
6. Test on a clean Windows VM. Publish `SHA256SUMS.txt`. Submit Defender/SmartScreen false positives through Microsoft’s file submission portal as “incorrectly detected as PUA” if needed. Never tell users to disable SmartScreen or Smart App Control.

For **SignPath Foundation**, add a public signing policy (which artifacts are signed, from which branch/workflow, who approves), a privacy policy URL, and MFA on maintainer accounts before applying. The publisher shown to users will be SignPath Foundation.

## Secret and workflow hygiene

- Keep `pull_request` workflows read-only and credential-free. `CI` currently has `contents: read` and no secrets.
- The unsigned `Release` workflow has `contents: write` only in the release job and uses the automatic `GITHUB_TOKEN`. It creates a **draft** first, checks that `*Setup*.exe`, `*.nupkg`, `releases.stable.json`, and `SHA256SUMS.txt` exist, and only then publishes.
- Pin third-party actions to full commit SHAs when signing or cloud credentials are added; Dependabot can keep them updated.
- Once signing is active, never use long-lived Azure client secrets stored in repository secrets; use OIDC and environment protection.
- Rotation: short-lived Artifact Signing certificates are issued daily; OV/EV cloud keys stay in the CA’s HSM. Document who can approve releases and how to revoke a compromised certificate profile.
