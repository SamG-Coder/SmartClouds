# Smart DLSS

NVIDIA DLSS Super Resolution as one of SmartCore's upscalers (SmartEngine `Graphics/Upscaling`),
written in C# alone: no C++ shim and no NVIDIA library linked in.

## How it reaches NGX from C#

NVIDIA ships DLSS behind NGX. Its SDK gives a static library and C++ headers, but the static library
does little more than find the NGX library the driver installs (`_nvngx.dll`, in the driver store),
load it, and call its exported functions. This module does the same:

- `Ngx/NgxCore.cs` finds `_nvngx.dll` where the driver records it (the registry keys NVIDIA's own
  loader reads, then the driver store), loads it with `NativeLibrary`, and takes its Vulkan
  functions as C# function pointers: `NVSDK_NGX_VULKAN_Init_ProjectID_Ext`, `GetCapabilityParameters`,
  `AllocateParameters`, `CreateFeature1`, `EvaluateFeature`, `ReleaseFeature`, `Shutdown1`, with the
  same arguments the static library passes.
- `Ngx/NgxParameters.cs` sets and reads NGX's parameter blocks. They are C++ objects; their methods
  are called through the object's table of virtual functions, by their places in it.
- `Ngx/NgxTypes.cs` lays out the few C structures NGX reads: an image handed to it, and what it is
  told when it starts.
- `DlssRuntime.cs` starts NGX once on the renderer's device, asks whether DLSS can run, and asks the
  size each mode draws the scene at. `DlssUpscaler.cs` is one mode as an upscaler.

## What it is given each frame

- The scene's colour: its samples averaged into one a pixel (SmartEngine's `upscale_resolve.comp`).
- Each pixel's depth and how far it has moved since the last frame (SmartEngine's `SceneMotion`,
  from the camera's motion: grass moving in the wind is taken as still).
- The camera's jitter: the scene is drawn a fraction of a pixel aside each frame, on the Halton
  sequence, and DLSS is told the shift.

DLSS records its work into the frame's own command buffer and makes an HDR picture at the window's
size, which the camera's last step tone maps.

## Using it

- An NVIDIA RTX GPU and its driver.
- The published game (`dotnet publish -c Release`). NGX looks up the file of the code that calls
  it; a build run by the .NET runtime compiles that code as it runs, in no file, and NGX fails on it.
  There the DLSS modes are listed as unavailable, with that reason.
- The DLSS runtime, `nvngx_dlss.dll`, from NVIDIA's DLSS SDK: beside `SmartCore.exe`, in a `dlss`
  folder beside it, or in a folder named by the `SMARTCORE_DLSS` environment variable. It is
  NVIDIA's and is not kept in this repository.

Then choose it on the settings page (Graphics), or `--upscaler dlss-quality` (also `dlss-dlaa`,
`dlss-balanced`, `dlss-performance`, `dlss-ultra-performance`). `SMARTCORE_NGX_LOG=1` (or `2`, for
more) passes NGX's own log lines into the game's log.
