# Offline Demo

Loads the model shipped with the app from **StreamingAssets** and never touches the network.

## Import

1. Open **Window > Package Manager**, select **uMecari**, open the **Samples** tab.
2. Click **Import** next to **Offline Demo**.

## Put the model in StreamingAssets

The sample expects:

```
Assets/StreamingAssets/uMecari/mecari_prons_pitch.bin.xz
```

Get the file (about 26 MB, release `models-20261212`) in one of these ways:

- Run another uMecari sample (e.g. Basic Analysis) once; it downloads the model to
  `Application.persistentDataPath/uMecari/`. Copy `mecari_prons_pitch.bin.xz` from there.
- Download it from the URL in `MecariModelCatalog.Get(MecariModel.PronsPitch).Url`
  (the Google Mecari GitHub release).

Copy the `.bin.xz` file as is (do not decompress it). Everything in StreamingAssets is included
in your build, so the app grows by the model size. Check the upstream model license before
redistributing it.

**Models are never committed to git.** Add the folder to your `.gitignore`, for example:

```
/Assets/StreamingAssets/uMecari/*.bin.xz
/Assets/StreamingAssets/uMecari/*.bin.xz.meta
```

## Run

1. Create an empty GameObject and add the **Offline Demo Sample** component
   (`UMecari.Samples.Offline.OfflineDemoSample`). No other setup is needed.
2. Enter Play Mode (you can disconnect the network to check). If the file is missing, the
   status line tells you where to put it.

## How it loads

| Platform | StreamingAssets is | Loading |
|---|---|---|
| Editor, Windows, macOS, Linux, iOS | a normal directory | `MecariAnalyzer.CreateFromFileAsync(path)` (reads and decompresses on a background thread) |
| Android | inside the APK/AAB (`jar:file://` URL); `System.IO` cannot open it | bytes via `UnityWebRequest`, then `MecariAnalyzer.CreateFromBytes` on a background thread |
| WebGL | an HTTP URL on the web server | bytes via `UnityWebRequest`, then `CreateFromBytes` on the main thread (no threads on WebGL; requires the uMecari WebGL backend) |

`UnityWebRequest` here only reads a local (or same-origin, on WebGL) file; no internet
download is made.

With **Verify Sha256** (default on) the file size and SHA256 are checked against
`MecariModelCatalog` before loading, which catches truncated copies or Git LFS pointer files.

### Why not `MecariModelManager.OfflineMode`?

Loading from a file or from bytes bypasses `MecariModelManager` completely: there is no catalog
lookup, no cache and no download, so `OfflineMode` does not need to be set. `OfflineMode` is
only relevant to `MecariAnalyzer.CreateAsync(MecariModel)`: when a model is not cached, it turns
the download into an error instead (also enabled with the environment variable
`UMECARI_OFFLINE=1`). Use that approach if you pre-populate the cache directory yourself:

```csharp
MecariModelManager.Default.OfflineMode = true;
var analyzer = await MecariAnalyzer.CreateAsync(MecariModel.PronsPitch); // throws if not cached
```

## Japanese fonts

The default IMGUI font may not render Japanese on every platform. Assign a font with Japanese
glyphs to the **Japanese Font** field if you see boxes instead of kana.
