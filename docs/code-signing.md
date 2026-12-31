# Code signing policy

**Status:** Winnow's installer isn't signed yet. This page describes how signing will work, and is here for the application to [SignPath Foundation](https://signpath.org). Until that's approved, no download is signed.

- **What gets signed:** `Winnow.exe` and `WinnowSetup.exe`, and nothing that isn't built from this repository.
- **How it's built:** by [GitHub Actions](../.github/workflows/release.yml), from the source on the `main` branch. Nothing is built or signed on someone's own computer.
- **Who is responsible:** Winnow is made by one person, [JSheeep](https://github.com/JSheeep), who writes and reviews the changes and approves each release for signing. Changes from others are reviewed before they're added.
- **Privacy:** see the [privacy policy](../PRIVACY.md).
- **What it changes on your PC:** it installs for your account only, without administrator rights. It only starts with Windows, takes over the Start button or replaces the taskbar if you choose that, and puts it back when you turn it off or uninstall it.

If something about a download looks wrong, [report it](../../../issues/new/choose).
