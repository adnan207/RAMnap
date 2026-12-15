# 001: Continuous sheen on hero background

Status: SUPERSEDED twice. Ponytail removed all animation; antislop-ui then restored the reference wash and edge line (no loop) plus a minimal 300ms ease-out tween on percent change only. No continuous sheen.

## Finding

Current hero motion (`HeroPanel` in `RAMnap/UI/MainForm.cs`, lines 463-549): the wash width and percent number tween 420ms ease-out only when the displayed percent changes, then stop. No loop exists. Product owner explicitly wants continuous motion instead of motion tied to RAM usage changes. This overrides the default no-loop guidance, so the loop is gated harder, not removed: reduced-motion users get no loop, and the timer stops while the panel is hidden (tray).

## Spec (exact values)

- Element: sheen band drawn in `HeroPanel.OnPaintBackground`, after the wash and its level edge, before text (text is drawn in `OnPaint`, so contrast is preserved).
- Purpose: identity motif (moonlight sweep across the hero, matching the amber "moon" accent language), always alive while the dashboard is visible.
- Cycle: 7000ms linear sweep. Band center travels from -15% to +115% of panel width (phase 0..1 mapped linearly), band width 240px, peak alpha 26 (white). (Raised from 16 after pixel-diff verification showed 16 was too faint to perceive in motion.) Horizontal linear gradient, transparent at both ends, peak at center. No easing (constant speed, so the band does not linger at the edges).
- Frame rate: single `System.Windows.Forms.Timer`. Interval 16ms while a percent tween is active, 33ms when only the sheen runs. Phase is computed from `Environment.TickCount64`, never incremented per frame, so timer jitter cannot change speed.
- Visibility gate: timer runs only when `Visible` is true and the handle exists. Start on `OnVisibleChanged` and `OnHandleCreated`, stop on hide, `OnHandleDestroyed`, and dispose.
- Reduced motion: if `SPI_GETCLIENTAREAANIMATION` is off, the sheen never draws, the timer never runs for it, and percent values snap (existing `ReducedMotionEnabled()` check, cached once in the constructor).
- Percent tween (unchanged): 420ms, strong ease-out `1-(1-t)^3` (bezier 0.23,1,0.32,1 approximation), retargets from the current displayed value when interrupted. When a tween finishes, the timer drops back to 33ms instead of stopping, because the sheen keeps running.
- Invalidation: only the `HeroPanel` invalidates. No other control repaints per frame.

## Steps

1. Add cached `_sheenEnabled` (constructor, from `ReducedMotionEnabled()`), `_tweenActive` flag.
2. Replace `StepAnimation` stop-at-end behavior: on tween completion set `_tweenActive = false`, interval back to 33, keep timer running if sheen enabled and visible.
3. Add `UpdateTimer()` helper: starts timer iff (sheen enabled or tween active) and `Visible` and `IsHandleCreated`; sets interval 16 or 33 accordingly.
4. Call `UpdateTimer()` from `SetTargetPercent`, `OnVisibleChanged`, `OnHandleCreated`.
5. Draw sheen in `OnPaintBackground` after the level edge line, only when `_sheenEnabled`.
6. Update the stale comment that says no decorative loop exists.

## Out of scope

- Corner overlay bugfix for the ListView header corner (separate antislop fix, same session).
- Stats, table, buttons, settings row.

## Verification

Build Release (0 warnings), publish to `RAMnap/dist`, launch, screenshot the window twice a few seconds apart: sheen band must be at different x positions, wash edge must still sit at the current percent, text must stay readable over the band. Feel-check: hide window to tray for 10 seconds (timer must be stopped, no CPU), show again (sheen resumes). With Windows animation effects off, sheen must be gone and percent must snap.
