# Publishing on winget

Users install packages from Microsoft's public repository [microsoft/winget-pkgs](https://github.com/microsoft/winget-pkgs). The first version is submitted by hand; later versions are submitted by `.github/workflows/release.yml`.

## First submission (Windows PC)

1. Add a `LICENSE` file to this repository (the manifest needs a license name).
2. Publish a release that contains `ConnectivityGadget-vX.Y.Z-win-x64-setup.exe`.
3. Run `winget install Microsoft.WingetCreate`, then `wingetcreate new <URL of the setup.exe>` and enter:

   | Field | Value |
   | --- | --- |
   | PackageIdentifier | `mohtashami740.ConnectivityGadget` |
   | PackageVersion | `X.Y.Z` (no `v`) |
   | PackageName | `Connectivity Gadget` |
   | Publisher | `mohtashami740` |
   | InstallerType | `inno` |
   | Architecture | `x64` |
   | Scope | `user` |
   | ProductCode | `{7B0C1C52-6E0B-4B7E-9C55-3D0A3F4E8A21}_is1` |
   | Package dependency | `Microsoft.DotNet.DesktopRuntime.10` |

4. Do not submit yet. If the tool did not ask for the dependency, add it to the `.installer.yaml` file:

   ```yaml
   Dependencies:
     PackageDependencies:
     - PackageIdentifier: Microsoft.DotNet.DesktopRuntime.10
   ```

5. Test: `winget settings --enable LocalManifestFiles` (administrator terminal), `winget validate <folder>`, then `winget install --manifest <folder>`.
6. Submit with `wingetcreate submit <folder>` and follow the pull request until it is merged.

## Automatic updates

After the first version is merged, create a **classic** GitHub token with the `public_repo` scope (wingetcreate does not support fine-grained tokens) and save it in this repository as the Actions secret `WINGET_TOKEN`. Every new release then opens an update pull request in winget-pkgs. Without the secret the step is skipped.
