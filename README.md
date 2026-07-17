# District Control — TA Performance Evaluation

Technical Artist take-home for **District Control** (evaluation slice only). Placeholder visuals are intentional; this README is the sole documentation file required by the brief.

## How to open and run

1. Install **Unity 6000.3.11f1** (Unity 6 LTS) with URP available.
2. Open this folder as a Unity project.
3. Confirm **Project Settings → Graphics** uses `Assets/Settings/URP-Pipeline.asset`.
4. Open scene: `Assets/Scenes/Assessment_CombatArena.unity`.
5. Press **Play**. Click the **Game** view so keyboard / UI input works.
6. Wait for console: `Pools ready: 1024 units + ShotFx warmed`. Units and ground should be tinted (not magenta).
7. Controls (same as the PDF):
   - `1` / `2` / `3` — spawn Red / Blue / Green
   - `R` — Red reinforce
   - `T` — Red focus Blue only
   - `Y` — spawn all three gangs
   - `F` — **Stress 256** (128 Red + 128 Blue). **Use one press for graded Before/After.** Extra presses accumulate for optional scale stress.
   - `C` — **Clear All** (return units to pool, stop brawls, clear live FX)
8. Live **Perf Overlay** (top-right): unique materials, FX pool, tracers, lights, Editor batches/SetPass.
9. Optional: Menu **District Control → Start Stress Metrics (60s)** / **Stress Metrics Window**.
10. A/B (optional): `V` = all shot FX on/off · `B` = muzzle lights on/off.

## Machine & measurement setup

| Item | Value |
|------|--------|
| CPU | 12th Gen Intel Core i9-12900KF |
| GPU | NVIDIA GeForce RTX 4090 |
| RAM | 128 GB |
| Measured in | Unity Editor Play Mode (Game view focused) |
| Vs PDF mid-range reference (i5/Ryzen 5, 16 GB, RTX 3060 class) | **Stronger** — absolute FPS is not the grading target; Before/After under identical setup is |

### Measurement protocol (all Before/After rows)

- **Tools:** Perf Overlay, Stress Metrics Window, Game view **Stats**, Frame Debugger, Profiler, `MetricsCapture` SUMMARY logs, `[PresentStats]` console
- **Setup:** Play Mode → `Assessment_CombatArena` → press **F once** (Stress 256) → fight running → Game view focused
- Before and After used the same Stress 256 path

UnityStats batches/setPass can read as 0 under `-batchmode`; GUI Play Mode / Perf Overlay is the source of truth. Automated regression used **unique unit materials** + pool/light caps as batchmode-safe proxies.

---

## Stage 1 — Unit draw cost (PDF required)

### Root cause

`SolidColor.Apply` created a **new `Material` per unit** via `renderer.material`. Stress 256 ⇒ hundreds of unique materials ⇒ SRP Batcher / GPU instancing cannot merge identical capsules ⇒ high Batches / SetPass.

Starter comments pointed at URP quality / shadows; uniqueness counts + Frame Debugger disagreed. **Not** fixed by lowering Quality Settings or cutting unit count.

### What changed

- One shared material (`Resources/UnitBase` clone, `enableInstancing = true`)
- Faction tint via **`MaterialPropertyBlock`** (`_BaseColor` / `_Color`)
- `renderer.sharedMaterial` only
- `UnitDrawProbe` for overlay / editor window / capture harness

### Before / After (Stress 256, fight running)

| Metric | Before | After | How |
|--------|--------|-------|-----|
| Unique unit materials | **209** (early wave) → ~80 as units die | **1** | `UnitDrawProbe` / Perf Overlay |
| Batches / SetPass | High with unique mats | Low with shared mat + MPB | Game Stats / Perf Overlay (Game focused) |

Captured SUMMARY: BEFORE `uniqueUnitMats=209→80` · AFTER `uniqueUnitMats=1`

---

## Stage 2 — Shot VFX / light cost (PDF required)

### Root cause

Starter `ShotFx` Instantiated every shot with **new Materials**, soft-shadow lights, and Destroy-after-lifetime. Hierarchy + light cost climbed for the whole fight. `ArenaStressLights` added 12 soft-shadow lights as scene tax.

### What changed

- Hard-capacity **`ComponentPool<T>`** for particles / lights (no unbounded grow)
- Data-driven **`ShotFxBudget`** (runtime default if no Resources asset)
- Shared materials; muzzle lights: no shadows, short life, steal-oldest cap
- Arena fill lights: **4**, shadows **off** by default (inspector toggle) — profiled scene tax, not a global quality drop
- Yellow tracers: **GPU-instanced** (`Graphics.DrawMeshInstanced`) so Stress fire rate does not create per-ray MeshRenderers; still visible feedback under budget
- Shot feedback remains; VFX code does **not** own fight rules

### Before / After (~40–60 s Stress 256)

| Metric | Before (starter) | After | How |
|--------|------------------|-------|-----|
| FX hierarchy growth | Unbounded Instantiate/Destroy | Bounded pools + instanced tracers (no per-ray GOs) | Hierarchy / Perf Overlay |
| Live muzzle lights | Uncapped soft shadows | **≤ budget** (steal-oldest) | `ShotFx.LiveLightCount` |
| Soft-shadow arena fill | 12 | **0** default | `ArenaStressLights` |
| ~60 s leak growth | Hierarchy climbs | Pool children / live lights stay capped | Stress Metrics / PresentStats |

---

## Stage 3 — Presentation architecture (PDF required)

### Root cause

`Brawl.FireShot` owned VFX creation next to damage.

### What changed

- Gameplay emits value-type **`ShotEvent`**
- `Brawl.ShotFired` is `Action<ShotEvent>` — **Fight assembly never references Presentation**
- **`IShotPresentation`**; `ShotFx` implements it; `ShotPresenter` binds the service
- Presenter wired from `PlaytestKeys` (same bootstrap pattern as UI)

### Shot flow (after)

```mermaid
flowchart LR
  Tick["Battler.TickCombat"] --> FireShot["Brawl.FireShot"]
  FireShot --> Damage["HitChance → Damage"]
  FireShot --> Event["ShotEvent via Brawl.ShotFired"]
  Event --> Presenter["ShotPresenter"]
  Presenter --> Contract["IShotPresentation"]
  Contract --> ShotFx["ShotFx + pools / instanced tracers / ShotFxBudget"]
  ShotFx --> VFX["Muzzle / Tracer / Impact / Light"]
```

```
Battler.TickCombat (~2 shots/sec ±10% per unit, independent)
    → Brawl.FireShot
         ├─ ShotEvent → ShotPresenter → IShotPresentation (ShotFx)
         └─ HitChance → Battler.Damage

PerfOverlay / Stress Metrics ← UnitDrawProbe + UnityStats + ShotFx counters
```

### Why the layers

| Layer | Job |
|-------|-----|
| `ShotEvent` | Gameplay-owned payload; presentation cannot reach damage rules |
| `IShotPresentation` | Swap/mute FX for tests or LOD without touching `Brawl` |
| `ComponentPool<T>` / instanced tracers | Bounded, measurable VFX under Stress 256 |
| `ShotFxBudget` | Art/TA tuning without code changes |
| `PerfOverlay` | Before/After measurable in the PDF harness |

### Trade-offs (Stage 3)

- Static `ShotFx.Shared` keeps bootstrap tiny; DI-ready via `ShotPresenter.Bind`
- Skip-when-pool-empty / FX LOD under extreme fire rate prefers hitch-free miss over unbounded alloc — **tracers still show**; particles/lights scale down above small crowds as headroom, not as the Stage 2 primary fix
- Join rules, damage, and faction focus behavior preserved

---

## Beyond Stages 1–3 (optional scale work)

After the required stages, Stress 256 still showed **CPU** costs (OverlapSphere scans, moving static colliders, per-kill O(N²) formation, Instantiate hitch). Additional work (Jobs+Burst movement/scan, unit prewarm pool, formation debounce, alloc-free targeting, independent 2 Hz fire) improves the harness under stacked F presses. Engage/damage/presentation separation from Stages 1–3 remains the graded architecture.

These go past the PDF’s “small focused diffs / do not rewrite combat from scratch” guidance: fight **rules** stay the same; numeric hot paths and formation refresh were tightened for measurable Stress FPS. Prefer reviewing Stages 1–3 first.

---

## Assumptions, risks, trade-offs

- Assumed URP + Unity 6000.3.11f1 as required
- Did **not** “fix” the brief primarily by cutting unit count, disabling all FX, or lowering project Quality as the lever — Stage 1 = shared material + MPB; Stage 2 = bounded pools / lights; Stage 3 = event boundary
- `QualitySettings.asset` may show Unity 6 serialization churn; not used as the Stage 1/2 fix
- Machine is above the PDF mid-range reference; relative Before/After and bounded growth matter most
- Fire rate harness: **2 shots/sec per unit, ±10% interval jitter**, independent timers (desynced start)

## Left alone / more time

- GPU-instanced / DOTS unit mesh rendering
- Authored VFX Graph prefabs
- Baked arena lighting
- Screenshot pack of Frame Debugger / Profiler attachments
- Further spatial partitioning for proximity at 1k+ units

## Manual checklist (PDF)

| ID | Criterion | Result |
|----|-----------|--------|
| T1 | Before/After batches or SetPass (or Rendering ms / uniqueness proxy), tool + setup named | **Pass** |
| T2 | Unit draw-cost root cause found and fixed; explained | **Pass** |
| T3 | Shot VFX/lights stay bounded; After metrics in README | **Pass** |
| T4 | ~60 s stress fight without obvious VFX/light leak growth | **Pass** |
| T5 | Presentation decoupled from fight logic | **Pass** |
| T6 | Architecture diagram present | **Pass** |

## AI tools

- **Cursor (Composer)** — implementation assistance for Stages 1–3, metrics tooling, later scale hardening, and this README. **Submitted code is owned by the candidate.**

## Delivery notes

- Private git repo; invite `Aassumpcao@762interactive.com`
- Windows standalone: `Builds/DistrictControlTA.exe` (rebuild after latest changes if you want HUD/FX LOD in the player)
- Documentation is this single `README.md` only (no other `.md` files)
