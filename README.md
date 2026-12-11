# Real-Time Procedural Weathering System (Unity URP)

A decoupled, real-time procedural weathering and GPGPU hydraulic erosion framework built for **Unity 6.3 LTS** using the **Universal Render Pipeline (URP)** and **DirectX 12**.

This project eliminates per-material CPU iteration and shader-variant batch splitting by combining an O(1) C# global uniform controller, a zero-keyword HLSL Uber Shader, analytic Oriented Bounding Box (OBB) shelter masking, and a dual-mode Compute Shader hydraulic erosion pipeline that drives persistent, scale-invariant vertex displacement.

## Key Features

- **Zero-Keyword** O(1) **Global Architecture:** `GlobalWeatherManager` broadcasts atmospheric states via `Shader.SetGlobalFloat` and `Shader.SetGlobalColor` without per-material C# iteration or shader keyword toggling, preserving full **SRP Batcher** compliance across heterogeneous materials.
- **Multi-Layer Procedural PBR Shading:** `MasterWeatheringShader` blends crevice-prioritised rust (dual-source AO via `SG_BaseAO`), surface wetness, procedural Voronoi specular micro-droplets (`DewDrops.hlsl`), and directional wind-driven snow while preserving base albedo, normal, metallic, and AO maps via per-material `ObjectWeatheringWeight`.
- **Analytic OBB Spatial Shelter Masking:** `WeatheringZone` volumes evaluate world-to-OBB transformations per pixel (`OutwardFromBounds` and `InwardFromBounds`) to block rain, snow, and erosion dynamically inside sheltered interiors without manual vertex painting.
- **Three-Mode GPGPU Hydraulic Erosion:** `HydraulicErosion.compute` (`CSMain`) simulates concurrent droplet scouring and deposition on ping-pong `RFloat` Render Textures, driving world-space, scale-invariant `27-tap` (`9-tap × 3`) triplanar vertex displacement (`ErosionDisplacement.hlsl`) across three modes:
   - **`PreCookedStatic`:** Loads an offline-baked `.asset` heightmap with zero runtime compute dispatch overhead.
   - **`RealTimeOnly`:** Starts from a clean heightmap and runs continuous runtime simulation (`16` thread groups / `1,024` droplets per frame).
   - **`Hybrid`:** Initialises the GPU ping-pong buffer from a pre-cooked `.asset` heightmap and continues real-time GPGPU erosion on top of it during Play Mode.

## System Architecture

```
[ CPU Layer (C# — O(1) Overhead) ]
GlobalWeatherManager.cs ──(Global Uniforms: Snow / Rust / Wetness / Wind / OBB)──┐
         │                                                                       │
         └──(Compute.Dispatch: 16 Thread Groups / Frame)──┐                      │
                                                          ▼                      │
- - - - - - - - - - - - - - - - CPU / GPU Boundary - - - - - - - - - - - - - - - │ - -
                                                          ▼                      │
[ GPU Compute Layer (HLSL) ]                                                     │
HydraulicErosion.compute ──► Ping-Pong RFloat Heightmap (PreCooked / RealTime)   │
                                                          │                      │
                                                          ▼                      │
[ GPU Rendering Layer (URP Zero-Keyword Uber Shader — SRP Batcher) ] <—————————————
Vertex Stage:   27-Tap Scale-Invariant Triplanar Displacement
       │
       ▼
Fragment Stage: OBB Shelter Masking ─► Dual-AO Rust ─► Wetness & Voronoi Dew ─► Snow
```

## Requirements

### Development & Minimum Operational Environment

| Component | Minimum Specification |
| --- | --- |
| **Engine** | Unity 6.3 LTS (Universal Render Pipeline, Linear Color Space) |
| **Graphics API** | DirectX 12 or Vulkan (Compute Shader & Shader Model 5.0+ support) |
| **Operating System** | Windows 10 / 11 (64-bit) |
| **GPU** | NVIDIA GeForce GTX 1060 (6 GB+ VRAM) or equivalent dedicated GPU |
| **CPU & RAM** | 4-Core x64 CPU, 16 GB RAM *(recommended)* |

## Getting Started

### 1. Extract the Source Archive

1. Extract the submitted `.zip` archive to a local directory with a short file path (e.g., `C:\UnityProjects\ProceduralWeathering\`) to avoid Windows path-length limits during Unity asset import.

### 2. Open in Unity

1. Launch **Unity Hub**, click **Add → Add project from disk**, and select the extracted project root folder.
2. Open the project using **Unity 6.3 LTS** (allow initial shader and library compilation to complete).
3. Verify that **DirectX 12** (or **Vulkan**) and **Linear Color Space** are enabled under *Project Settings → Player*.
4. Open the demonstration scene (`ShowcaseCourtyard`) or the stress-test benchmark scene (`1,000` heterogeneous `Barrel_03` instances).

### 3. Quick Usage

#### A. Setting Up & Using `GlobalWeatherManager`

1. **Add to Scene:** In a new scene, create an empty GameObject (e.g., `GlobalWeatherManager`) and attach the `GlobalWeatherManager.cs` script. *(In `ShowcaseCourtyard`, simply select the existing `GlobalWeatherManager` object in the Hierarchy.)*

2. **Assign Compute Shader:** Drag and drop `HydraulicErosion.compute` into the Compute Shader slot in the Inspector to enable GPGPU erosion.

3. **Adjust Global Weather Parameters:** In Edit Mode or Play Mode, tune the Inspector sliders to update all weathered materials simultaneously at $O(1)$ CPU cost:
   * `globalSnowCoverage` & `globalSnowThickness`: Controls snow accumulation coverage and vertex inflation.
   * `windDirectionXZ` & `windStrength`: Shifts directional snow accumulation onto windward vertical surfaces.
   * `globalRustSpread`: Expands crevice-prioritised metallic rust.
   * `globalWetness` & `rainIntensity`: Darkens surfaces, increases specular smoothness, and populates Voronoi micro-droplets.

4. **Select Hydraulic Erosion Mode (`erosionMode`):**
   - **`PreCookedStatic`:** Assign a pre-baked erosion `.asset` heightmap to display deterministic erosion with zero runtime compute dispatch cost.
   - **`RealTimeOnly`:** Set `mapResolution` (`512` or `1024`) and `threadGroupsPerFrame` (`16`), and ensure `rainIntensity > 0` during Play Mode to continuously carve a fresh ping-pong `RFloat` heightmap.
   - **`Hybrid`:** Assign a pre-baked erosion `.asset` as the starting baseline, then enter Play Mode with `rainIntensity > 0` to continue carving additional real-time erosion grooves on top of the pre-cooked state. Use the reset control in the Inspector to restore the buffer.

#### B. Baking a Pre-Cooked Erosion Heightmap

1. Select `GlobalWeatherManager` in the Hierarchy and configure the offline baking parameters in the Inspector:
   - `mapResolution`: Target texture resolution (e.g., `512 × 512` or `1024 × 1024`).
   - `seed`: Deterministic random seed (e.g., `1337`) for reproducible channel patterns.
   - **Iterations & Batching:** Set the target iteration count (e.g., `500`, `1,500`, or `3,000`), `threadGroupsPerFrame` (`16`), and `flushBatchSize` (`250`, which triggers periodic `GL.Flush()` calls to prevent Windows DX12 2-second TDR timeouts).
2. Click the **Bake / Pre-Cook Erosion Heightmap** button in the `GlobalWeatherManager` Inspector.
3. Save the generated `RFloat` `.asset` file to your project folder and assign it to the pre-cooked heightmap slot when using `PreCookedStatic` or `Hybrid` mode.

#### C. Using the Baked Vertex AO Tool

1. Open the **Vertex AO Baker** Editor utility from the Unity Editor menu / Inspector tool window. (Tools -> Weathering -> Bake Vertex Color AO)
2. Select the target 3D mesh(es) in the Scene or Project window that lack a dedicated 2D Ambient Occlusion map (or require geometry-accurate crevice occlusion).
3. Run the bake operation to compute raycast/geometric ambient occlusion and store the normalised occlusion values directly into the mesh's **Vertex Colours**.
4. On the object's `MasterWeatheringShader` material, enable `useVertexAO` (`true`) and adjust `AOStrength` (e.g., `1.0`) so `SG_BaseAO` prioritises rust growth inside baked geometric crevices.

#### D. Material Setup

Assign `MasterWeatheringShader` to any 3D mesh material, plug in its base PBR textures (Albedo, Normal, Metallic, AO), and tune `ObjectWeatheringWeight` (`0.0` for clean/isolated props, `1.0` for full weathering).

#### E. Spatial Shelter Zones

Place a `WeatheringZone` volume over covered interiors (e.g., roofs or rooms) and configure `OutwardFromBounds` or `InwardFromBounds` along with `edgeFadeDistance` to block rain, snow, and erosion inside the bounds.

## Performance Benchmarks

Benchmarks were captured in a **Windows x64 Standalone Development Build** (`1920 × 1080`, DirectX 12) over **300 steady-state frames** across **1,000 heterogeneous `Barrel_03` instances** (`5.2M` rendered triangles across opaque, depth-normal, and shadow passes).

- **Test Hardware:** ASUS ROG Strix G16 (AMD Ryzen 9 8940HX, 32 GB RAM, NVIDIA GeForce RTX 5050 Laptop GPU 8 GB, Windows 11 64-bit).
- **Batching Efficiency:** All configurations maintained **`12` SetPass Calls** and **`32` Batches** (`SRP Batcher`).

| Test ID | Configuration | Active CPU (ms) | GPU Time (ms) | Avg FPS | Erosion VRAM (MB) |
| --- | --- | --- | --- | --- | --- |
| **PT-01** | Standard `URP/Lit` Baseline | 0.89 | 1.431 | 243.3* | 0.0 |
| **PT-02** | `MasterWeatheringShader` + `PreCookedStatic` (`512 × 512`) | 0.92 | 5.047 | 197.4 | 1.0 |
| **PT-03** | `MasterWeatheringShader` + `RealTimeOnly` (`512 × 512`) | 0.99 | 4.940 | 198.5 | 2.0 |
| **PT-04** | `MasterWeatheringShader` + `RealTimeOnly` (`1024 × 1024`) | 0.96 | 6.097 | 160.9 | 8.0 |

**In PT-01, wall-clock frame rate is capped by 240 Hz DX12 swap-chain presentation pacing (`~4.17 ms`). Active CPU Time isolates main-thread work (`PlayerLoop − WaitForLastPresentationAndUpdateTime`).*

## Known Limitations & Asset Guidelines

- **Mesh Topology (`Bevelled Normals`):** World-space vertex displacement offsets vertices along interpolated normals. Unbevelled `90°` hard-edge meshes with split normals will exhibit seam separation; use bevelled edges or averaged smooth normals for displaced assets.
- **Thin-Walled Geometry:** Extreme inward displacement amplitudes (`0.025–0.03 m`) may cause self-intersection on thin-walled props; tune per-material `maxDisplacementDepth` accordingly.
- **PBR Workflow Dependency:** Designed specifically for Physically Based Rendering (PBR) pipelines and not intended for Non-Photorealistic Rendering (NPR) / cel-shaded styles.

## Author & Academic Context

- **Author:** Ng Jun Yong
- **Programme:** Bachelor of Computer Science (Honours) in Interactive Software Technology
- **Institution:** Tunku Abdul Rahman University of Management and Technology (TARUMT)
- **Supervisor:** Ts. Andrew Tan Khin Huat

## License

This project was developed as a Final Year Project (FYP) for academic purposes.