# Working on Notch by N7

Read [LICENSE](LICENSE) before modifying or sharing a build. Keep the original notices in the app, installer and distribution materials.

## Repository layout

| Path | Contents |
| --- | --- |
| src/ | WPF windows, controllers, native interop and services |
| assets/ | Branding, bundled fonts and their license |
| installer/ | Inno Setup wizard definition |
| scripts/ | Font embedding and release packaging |
| docs/ | Screenshots used in the README |

## Before submitting a change

- Build from a fresh checkout using the [build instructions](README.md#build). Keep generated files in .build/ and dist/.
- Verify expansion, collapse, keyboard navigation, tray exit and persistence after a restart. Check both surfaces at multiple sizes.
- For media changes, test play, pause, seek, track changes and missing lyrics. Check the empty state with no active player.
- For packaging changes, install twice in a test account and uninstall. Check shortcuts, startup and retained preferences.
- Include Windows version, display scaling and reproduction steps in bug reports. Remove personal information from screenshots and logs.
