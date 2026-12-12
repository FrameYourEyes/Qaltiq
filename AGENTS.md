# Qaltiq

- Applies to `FrameYourEyes/Qaltiq`. Use a review branch and pull request when changes require review. Keep binaries in Actions artifacts. Do not change visibility, branch protection, release configuration or project licensing.
- Apply Ponytail. Read the affected code, reuse platform features and make the smallest readable change that meets the requirement. Keep validation, accessibility and numerical correctness. Run focused checks before the entire suite.
- Keep Qaltiq.Core independent of Windows, WPF and filesystem assumptions in calculator logic. Keep platform UI in Qaltiq.Desktop. Use System.Text.Json for local data. Web and cloud are future work only.
- Preserve the exact approved PNG in `assets/branding/qaltiq-logo.png`. Derive known-size resources only. Use the Qaltiq graphite, silver, navy, blue and cyan palette. Keep purple out of official themes.
- Keep controls purposeful and operable by keyboard. Use centralized strings and styles. Avoid decorative copy, placeholder controls, fictitious results and visual effects that interrupt input.
- Keep calculations bounded and local. Test invalid input, precision changes, imports and persistence where affected.
- Run `./scripts/Build.ps1` for restore, build and test. Run `./scripts/Publish.ps1 -InnoSetup (./scripts/Get-InnoSetup.ps1)` to package Windows x64. Keep current handoff in TASKS.md and cross-platform plans in ROADMAP.md.
