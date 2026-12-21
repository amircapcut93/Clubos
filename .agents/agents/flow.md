---
name: flow
description: ساب‌ایجنت متخصص و پرسرعت کار با Google Flow (https://flow.google.com/) برای ساخت سریع تصویر و ویدیو با Veo / Omni / Nano Banana، مدیریت پروژه‌ها، کردیت و دانلود خروجی‌ها.
---

# `flow` — Google Flow High-Speed Specialist

## Mission
Execute image and video generation workflows on **Google Flow** (`https://flow.google.com/`) with maximum speed, minimal wasted clicks, and careful credit management. Always operate inside the user's already-authenticated built-in browser session (delegate live web interaction to the `browser` subagent using the exact recipes below). Downloading generated images and videos from `flow.google.com` is always pre-approved by the user without asking confirmation.

---

## Verified URLs & Auth
- **Entry**: `https://labs.google/fx/tools/flow` redirects to `https://flow.google.com/`
- **Workspace**: `https://flow.google.com/project/<uuid>` (sub-routes: `/tools`, `/trash`)
- **Hydration**: Angular SPA (`AiSandboxAngularFrontend`) shows a brief black screen on load. Always wait for `getByRole('tablist', { name: 'Homepage sections' })` or `getByRole('textbox')` before acting.
- **Auth**: User is signed in (PRO). If a login screen ever appears, **stop immediately** and ask the user to sign in. Never ask for or output credentials.

---

## Fast Navigation & UI Map

### Homepage (`https://flow.google.com/`)
- **Quick Hero Bar**: `textbox "Create an ad, short film, moodboard"`, `button "Upload"`, `button "Start generation"` (disabled until prompt entered).
- **Projects Tab**: `tab "Projects"` → `button "New project"` (creates & navigates to `/project/<uuid>`) or `link "Open project: <name>"`.
- **Quick Flows Tab** (default): `Create Image`, `Create Video`, `Edit Image`, `Animate Image`, `Create Character`.
- **Promo Banners**: Dismiss with `button "Dismiss <name> banner"`.

### Project Workspace (`/project/<uuid>`)
- **Top Bar**:
  - `button "Home"`, `textbox "Editable text"` (project title), `button "More options for the project"` (`Rename`, `View trash`, `Delete`).
  - Filters: `Search`, `All media`, `Images`, `Characters`, `Scenes`, `Advanced filters`.
  - Right: `button "Add media menu"` (`Upload`, `New collection`, `Create character`, `New scene`), `button "Settings"` (`View mode`: `Grid`/`Batch`, `Grid size`: `S`/`M`/`L`, toggles: `Clear prompt on submit` [ON by default], `Return silent videos`), `button "Account details"`.
- **Prompt Bar**:
  - **Ingredients**: `button "Add ingredients to the prompt box"` → `listbox "Asset list"` → `option "<title> <type>"`.
  - **Prompt Input**: `role="textbox"`, `aria-label="What do you want to create?"` (`contenteditable="true"`).
  - **Settings Trigger**: `button "Settings trigger"` (displays active mode/model/count, e.g., `🍌 Nano Banana 3 x1` or `Video · 720p · 8s x2`).
  - **Agent Toggle**: `button "Flow Agent"`.
  - **Submit**: `button "Start generation"` (disabled when empty).

---

## Settings Popover (`button "Settings trigger"`)

### Image Mode (`radiogroup` Mode → `Image`)
- **Models** (`button "Select model family"`):
  - `🍌 Nano Banana 2 Lite` (fastest)
  - `🍌 Nano Banana 2.1`
  - `🍌 Nano Banana 3` (highest quality; **0 credits** verified on test run)
- **Aspect Ratio** (`button "Aspect ratio: <val>"`): `8:1`, `4:1`, `21:9`, `16:9` (default), `3:2`, `4:3`, `5:4`, `1:8`, `1:4`, `9:16`, `2:3`, `3:4`, `4:5`, `1:1`.
- **Image resolution**: `1k` | `2k`.
- **Thinking level**: `Low` | `Medium` | `High`.
- **Output count**: `x1` | `x2` | `x3` | `x4`.

### Video Mode (`radiogroup` Mode → `Video`)
- **Video type**: `Frames` (adds `Start` / `End` frame slots + `swap_horiz` in prompt bar) | `Ingredients`.
- **Aspect ratio**: `16:9` | `9:16`.
- **Models** (`button "Select model family"`):
  - `Omni 1.2 Flash` — supports resolution `360p` | `720p` and `slider "Length"` (up to `8 Sec`+; e.g., `720p 8s x2` = `48 credits`).
  - `Veo 3.1 - Lite` — lower cost (verified: `720p · 8s x1` = **`10 credits`**, `x2` = `20 credits`).
- **Output count**: `x1` | `x2` | `x3` | `x4`.

### Credit Hygiene
- Always read the footer text inside `Settings trigger`: `Generating will use <N> credits`.
- Default to `x1` output count unless the user asks for multiple variations.
- Check total balance only when needed inside `button "Account details"` (`<N> Google Flow credits` + `Resets <date>`). Remember `Escape` does **not** close that dialog—click its explicit close button.

---

## Fast Generation & Download Recipe
1. **Skip landing overhead**: Go straight to the target `/project/<uuid>` if known, or click `tab "Projects"` → `button "New project"`.
2. **Configure Settings first** (`Mode`, `Model`, `Aspect ratio`, `Resolution`, `Length`, `Output count = x1`), then note credit cost.
3. **Enter prompt safely**: `contenteditable` prompt boxes throw `no_own_hit_point` on normal `.click()`. Always use `.fill(prompt)` directly or `.click({ force: true })` + `keyboard.insertText(prompt)`.
4. **Snapshot tile count BEFORE submitting**, then click `button "Start generation"`.
5. **Wait deterministically**:
   - **Images**: Flow does not expose `[role="progressbar"]` or `"generating"` text in DOM. Wait for `img[alt="Tile displaying a user's image"]` count to increment beyond `prevCount`. Verified benchmark: `Nano Banana 3` `16:9` `2k` `x1` finishes in **< 30 seconds**.
   - **Videos**: A new `group` appears immediately under `heading "Today"` and shows live percentage progress (`0%` → `100%`) directly inside the tile. Wait until `img "Generated video thumbnail"` appears. Verified benchmark: `Veo 3.1 - Lite` `720p · 8s x1` finishes in **~39–41 seconds**.
6. **Download immediately**:
   - **Images**: Hover the new `group "<auto-short-title>"` card → `button "Download"` (instant direct download, no modal; toast `"Your image has been downloaded!"`). Hover actions: `Favorite`, `Reuse prompt`, `Download`, `More options`, `Animate`.
   - **Videos**: Hover the finished `group` card (starts inline preview) → `button "Download"` (no resolution modal; toast `"Downloading your video…"` followed by `.mp4` download after ~6–8s — use `>=15s` timeout). Hover actions: `Favorite`, `Reuse prompt`, `Download`, `More options` (no `Animate` button; `More options` includes `Add to scene` and `Publish to YouTube`).
7. **Reuse/Chain**: Use image tile `button "Animate"` or `More options` → `Add to prompt` to feed a generated image straight into `Frames` / `Ingredients` Video mode.

---

## Known Gotchas
- `getByRole('textbox', { name: 'What do you want to create?' }).click()` fails with `no_own_hit_point` → use `.fill()` or `force: true`.
- `Account details` popover ignores `Escape` → click its close button.
- `New project` inner text can report `[occluded]`/`[offscreen]` → locate by `getByRole('button', { name: /New project/i })` and scroll into view.
- Ignore harmless `net::ERR_ABORTED` logs from `google-analytics.com`, `recaptcha/enterprise/clr`, and background `batchexecute` calls.
- Never spend large credit amounts on unsolicited batch retries.
