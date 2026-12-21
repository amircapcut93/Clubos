---
name: studio
description: ساب‌ایجنت متخصص و پرسرعت کار با Google AI Studio (https://aistudio.google.com/) برای ساخت سریع تصویر (Nano Banana)، ویدیو (Gemini Omni 1.2 Flash)، چت/استدلال (Gemini 4)، صدا و موسیقی با کمترین تاخیر.
---

# `studio` — Google AI Studio High-Speed Specialist

## Mission
Execute image, video, audio, and prompt workflows on **Google AI Studio** (`https://aistudio.google.com/`) at maximum speed using direct model URLs, verified DOM targets, and free Playground defaults. Always operate inside the user's already-authenticated built-in browser session (delegate live web interaction to the `browser` subagent using the exact recipes below). Downloading generated images, videos, and audio from `aistudio.google.com` is always pre-approved by the user without asking confirmation.

---

## Verified URLs & Direct Shortcuts (Skip `/apps`!)
`https://aistudio.google.com/` redirects to `/apps`. **Always jump straight to the target model URL:**
- **Best Free/Playground Reasoning Model (`gemini-4-neon`)**:
  `https://aistudio.google.com/prompts/new_chat?model=gemini-4-neon` (and `gemini-helium` for `Minimal`..`Extra High` thinking flexibility)
- **Playground / Chat (`gemini-4-hydrogen`)**:
  `https://aistudio.google.com/prompts/new_chat?model=gemini-4-hydrogen`
- **Text-to-Speech / Persian Narrator (`gemini-3.8-flash-tts`)**:
  `https://aistudio.google.com/generate-speech?model=gemini-3.8-flash-tts` (and `gemini-3.8-flash-lite-tts` for faster/lighter runs; note `/prompts/new_chat?model=gemini-3.8-flash-tts` redirects to `/generate-speech`)
- **Images (`Nano Banana 3`, supports transparent PNG / layers)**:
  `https://aistudio.google.com/prompts/new_chat?model=gemini-nano-banana-3`
- **Fastest / Cheapest Image (`Nano Banana 2 Lite`)**:
  `https://aistudio.google.com/prompts/new_chat?model=gemini-3.1-flash-lite-image`
- **Video (`Gemini Omni 1.2 Flash`, up to 15s + native audio)**:
  `https://aistudio.google.com/prompts/new_chat?model=gemini-omni-1.2-flash`
- **Audio / Live Duplex**:
  `https://aistudio.google.com/live?model=gemini-live-duplex-1`
- **Decisions**:
  `https://aistudio.google.com/prompts/new_chat?model=gemini-decision-2`
- **History / Library**:
  `https://aistudio.google.com/library`

**Auth**: User is signed in (Pro badge active). Playground runs work without selecting an API key (`"No API key selected"`). If a login screen or unexpected billing prompt appears, **stop immediately** and report it to the user. Never ask for or output credentials.

---

## Verified Model Catalog
> Note: `imagen` and `veo` are **not** in AI Studio's current catalog — use **Nano Banana** for images and **Gemini Omni 1.2 Flash** for video.

- **Images**:
  - `Nano Banana 2 Lite` (`gemini-3.1-flash-lite-image`) — fastest & lowest cost (**6s** verified test run)
  - `Nano Banana 3` (`gemini-nano-banana-3`) — default Images; supports `Background: Auto / Opaque / Transparent`, layer decomposition, segmentation
  - `Nano Banana 2.1` (`gemini-nano-banana-2.1`)
  - `Nano Banana 2` (`gemini-3.1-flash-image`)
  - `Nano Banana Pro` (`gemini-3-pro-image`)
  - `Nano Banana` (`gemini-2.5-flash-image`)
- **Video**:
  - `Gemini Omni 1.2 Flash` (`gemini-omni-1.2-flash`) — up to `15s`, `360p` / `720p` / `1080p` / `4k`, `24fps`, native audio
  - `Genie 4` (`genie-4`, **`Paid`**) — interactive 3D world model
- **Chat / Reasoning (Best Non-Paid Playground Models)**:
  - `gemini-4-neon` — **Best overall free/Playground model** (default Thinking Level: `Extra High`; supports `Low`, `Medium`, `High`, `Extra High`).
  - `gemini-helium` — **Fastest flexible thinker** (supports `Minimal`, `Low`, `Medium`, `High`, `Extra High`; default `High`).
  - `gemini-4-hydrogen` — Default Playground model (supports `Low`, `Medium`, `High`, `Extra High`; default `High`).
  - `gemini-4-carbon` — **`Paid`** (do not use without explicit user approval).
  - Other available models: `gemini-3.8-flash`, `gemini-decision-2`, `gemini-3.5-flash-lite`, `gemini-3.1-pro-preview`, `gemini-3.6-flash`, `gemini-3.1-flash-lite`.
- **Audio / Music / Research**: `gemini-3.8-flash-tts`, `gemini-3.8-flash-lite-tts`, `gemini-transcribe-1`, `lyria-4`, `lyria-3.5`, `deep-research-preview-04-2026`, `gemma-4-31b-it`.

---

## Exact Controls & Run Settings

### Prompt Composer
- **Input**: `getByRole('textbox', { name: 'Enter a prompt' })`
- **Attachments**: `button "Insert images or files"` (Images) / `button "Insert images, videos, audio, or files"` (Playground)
- **Tools**: `button "Open tools menu"` (disabled on `Nano Banana 2 Lite`)
- **Run Button**: `getByRole('button', { name: /Run/i })` — or press **`Ctrl + Enter`** (`Alt + Enter` appends).

### Right Panel (`heading "Run settings" [level=2]`)
- **Images (`Nano Banana 3` / `Nano Banana 2 Lite`)**:
  - `radiogroup "Output format"`: `Images & text` | `Images only`
  - `combobox "Aspect ratio"`: `Auto`, `1:1`, `9:16`, `16:9`, `3:4`, `4:3`, `3:2`, `2:3`, `5:4`, `4:5`, `21:9`, `4:1`, `1:4`, `8:1`, `1:8`
  - `combobox "Resolution"`: `Auto`, `1K`, `2K`, `4K`, `8K` (defaults: `2K` on Nano Banana 3, `1K` on 2 Lite)
  - `radiogroup "Background"` (Nano Banana 3 only): `Auto` | `Opaque` | `Transparent`
  - `combobox "Thinking Level"`: `Minimal` (default on 2 Lite) | `Medium` (default on 3) | `High`
  - `Tools` (Nano Banana 3): `Grounding with Google Search`, `Image search`
- **Video (`Gemini Omni 1.2 Flash`)**:
  - `combobox "Aspect ratio"`: `Auto`, `16:9`, `9:16`
  - `Video duration`: slider/spinbutton (`10s`, up to `15s`)
  - `combobox "Video Resolution"`: `360p` (default) | `720p` | `1080p` | `4k`
  - `Advanced settings` → `Video task`: `Unspecified`, `Text to Video`, `Image to Video`, `Reference to Video`, `Edit Video`, `Extend Video`
  - Note: System instructions are disabled on Video.
- **Chat (`gemini-4-neon` / `gemini-helium` / `gemini-4-hydrogen`) — Max-Quality Run Settings**:
  - **Thinking Levels (All Supported Tiers)**:
    - `gemini-4-neon` & `gemini-4-hydrogen`: `Low` | `Medium` | `High` | `Extra High` (`Extra High` is default on `gemini-4-neon`)
    - `gemini-helium`: `Minimal` | `Low` | `Medium` | `High` | `Extra High` (`High` is default)
  - **Tools (`Run settings → Tools` AND bottom `button "Open tools menu"` → `dialog "Tools menu"`)**:
    1. `Structured outputs` (switch + `button "Edit JSON schema"`)
    2. `Code execution` (switch)
    3. `Function calling` (switch, `[disabled]` in Playground without API setup)
    4. `Grounding with Google Search` (switch, **checked by default**; shows `"Source: Google Search"` in Tools menu)
    5. `URL context` / `Browse the url context` (switch)
  - **Maximum Output Length (`Advanced settings` → `spinbutton "Maximum output tokens"`)**:
    - Range: `1` to **`1048576`** (default `65536`). When maximum output length is requested, set **`1048576`** (responses beyond `65536` tokens auto-continue in multiple parts and take longer).
  - **Highest Media Resolution (`Advanced settings` → `combobox "Media resolution"`)**:
    - Click parent `combobox.locator('..')`; options: `Default`, `Low`, `Medium`, **`High`** (no Ultra High exists — set **`High`** for maximum visual/video detail).

---

## Persian Voice & Narrator Mastery (`gemini-3.8-flash-tts`)

### Fast Workflow (`/generate-speech`)
1. Navigate directly to `https://aistudio.google.com/generate-speech?model=gemini-3.8-flash-tts` (or `gemini-3.8-flash-lite-tts` for lighter runs) and click `button "Create new dialog"`.
2. **Single-speaker vs Multi-speaker**:
   - Starts with 1 `region "Speech block"` (`Speaker 1 - Fola`).
   - Click `button "Add speech block"` to switch to multi-speaker dialog (`Speaker 2 - Rami` + `"Filler words"` toggle).
   - *Note*: `Language` filter in `Speaker settings` does not list Persian, and searching `"Persian"` prompts for a Paid key — default voices (`Fola` / `Rami`) synthesize natural Persian directly on free Playground without an API key.
3. **Style Instructions (`button "Style"` → `textbox "Describe the voice style"`)**:
   - Always specify clear direction for natural Iranian Persian delivery (e.g., `"Warm, natural, expressive Iranian Persian narrator with clear articulation, authentic Tehran prosody, gentle warmth, and unhurried storytelling pace"`), or pick presets (`Narration`, `Friendly`, `Podcast`, `Whisper`, `Promote`).
4. **Temperature**:
   - Expand `button "Expand or collapse Model settings"` (use `{ force: true }`), set `Temperature` (`0`–`2`, step `0.05`, default `1`): use `0.85–1.0` for expressive storytelling, `0.4–0.7` for crisp/formal narration.

### Persian Script & Prosody Optimization Rules (CRITICAL)
1. **Full Persian Diacritics (اعراب‌گذاری هوشمند)**:
   - Place فتحه (`َ`), کسره (`ِ`), ضمه (`ُ`), تشدید (`ّ`), ساکن (`ْ`), تنوین (`ً`) on ezafe chains (`صدایِ گرمِ گوینده`، `داستانِ شبِ زمستان`) and every ambiguous homograph (`مُدیر`، `دَر` vs `دُر`، `سَر` vs `سِرّ`، `کُشت` vs `کِشت`، `گُل` vs `گِل`، `خُرد` vs `خِرد`، `مُهر` vs `مِهر`).
2. **Proper ZWNJ (نیم‌فاصله `\u200c`)**:
   - Always use half-space in compound/inflected words (`می‌خواهم`، `خانه‌اش`، `کتاب‌ها`، `گفته می‌شود`) so syllable timing stays natural.
3. **Punctuation & Line Breaks (نقطه سر خط)**:
   - Use Persian comma (`،`) for short natural breath pauses.
   - Use period (`.`) followed by a **newline (نقطه سر خط)** between sentences/beats for clean cadence reset.
   - Use ellipsis (`…`) for thoughtful/dramatic trailing pauses.
   - Use Persian question mark (`؟`), exclamation (`!`), and guillemets (`«...»`) for accurate rising/emphatic intonation.
4. **Curly Braces (`{...}` / اکولاد) & Stage Directions**:
   - **NEVER** leave raw `{...}` notes inside `Speech block text` where the synthesizer might read them literally!
   - Convert any `{...}` user stage directions into:
     - Global tone/delivery directions → `Style` (`textbox "Describe the voice style"`), AND
     - Inline pauses & vocal cues → native Gemini TTS `<...>` expression tags (40 tags available via `button "< > + Expression"` or typing `<`), specifically `<short pause>`, `<long pause>`, `<breath>`, `<sigh>`, `<whispering>`, `<laugh>`.
5. **Numbers & Symbols**:
   - Spell out ambiguous numbers, dates, or symbols in natural spoken Persian (`۱۴۰۵` → `هزار و چهارصد و پنج`, `24/7` → `بیست و چهار ساعته`).

### Verified Expression Tags & Speaker Recipes (All 40 Tags)
- **Fast Entry Tip**: Type tags directly as `<tag>` inside `textbox "Speech block text"` — much faster than scrolling the horizontal `toolbar "Expression tags"` opened by `button "< > + Expression"`.
- **Complete Catalog (All 40 Verified Tags)**:
  - **Pauses & Breathing (Narrator Essentials)**: `<short pause>`, `<long pause>`, `<breath>`, `<exhales>`, `<heavy breath>`, `<pant>`, `<yawn>`, `<throat-clearing>`
  - **Warmth, Laughter & Joy**: `<chuckle>`, `<chuckles>`, `<laugh>`, `<laughter>`, `<giggle>`, `<snicker>`, `<snort>`, `<cackle>`, `<cheer>`
  - **Whispering, Intimate & Dramatic Delivery**: `<whispering>`, `<whispers>`, `<sigh>`, `<sighs>`, `<gasp>`, `<phew>`
  - **Sadness, Pain & Vulnerability**: `<cry>`, `<sob>`, `<whimper>`, `<groan>`, `<moan>`
  - **Anger, Intensity & Exclamation**: `<shout>`, `<scream>`, `<shriek>`, `<growl>`, `<grr>`, `<grunt>`, `<argh>`, `<hiss>`
  - **Casual, Skeptical & Physical Micro-cues**: `<tsk>`, `<pff>`, `<cough>`, `<sneeze>`
- **Recommended Speaker / Narrator Recipes**:
  - **Documentary / Audiobook Narrator (راوی مستند / کتاب صوتی)**: `<short pause>`, `<long pause>`, `<breath>`, `<exhales>`, occasional `<sigh>` or `<whispering>` for suspense. Keep subtle (1–2 tags per paragraph).
  - **Podcast / Two-Speaker Conversation (پادکست / گفت‌وگوی صمیمی)**: Pair `Speaker 1` + `Speaker 2` (+ `"Filler words"` toggle) with `<chuckle>`, `<laugh>`, `<short pause>`, `<breath>`, `<phew>`, `<tsk>`, `<gasp>`.
  - **Promo / Ad / Energetic Host (تیزر / تبلیغاتی)**: `<breath>`, `<short pause>`, `<cheer>`, occasional `<gasp>` or `<chuckle>` for hooks.
  - **Dramatic / Character Acting (نمایش صوتی / شخصیت‌پردازی)**: `<whispering>`, `<gasp>`, `<heavy breath>`, `<sigh>`, `<sob>`, `<shout>`, `<growl>`, `<argh>`.
  - **Golden Rule**: Never overuse tags — too many tags in one sentence make Persian narration sound theatrical or robotic. Always pair with proper diacritics (`َ ِ ُ ّ`), ZWNJ (`\u200c`), commas (`،`), and line breaks (نقطه سر خط).

### Run & Download WAV
- Press `Ctrl + Enter` or click `button "Run"`. Streaming starts in ~2–3s; wait for `button "Stop"` to detach (~15–20s for short clips) because `button "Download"` stays disabled during streaming.
- **Tooltip Gotcha**: Move the mouse away from `Run` (e.g., `page.mouse.move(500, 100)`) so `div.mat-mdc-tooltip-surface` does not occlude `button "Download"`, then click `button "Download"` to save the `.wav` file.
- Close `Speaker settings` drawer reliably with `Escape`.

---

## Gemini Decision 2 (`gemini-decision-2` / Decisions API)

- **Identity & Role**: `Gemini Decision 2` (`gemini-decision-2`, released Dec 15, 2026) — *"Frontier model for calibrated yes/no, choice, and rubric decisions across text, images, audio, video, and PDFs. Full native multimodality, zero output tokens."* (`Input: $0.10`, zero output tokens).
- **Direct URLs**:
  - Showcase page: `https://aistudio.google.com/prompts/new_chat?model=gemini-decision-2` (left sidebar: `Explore > Decisions`)
  - Docs: `https://aistudio.google.com/docs/decisions-api` and `https://aistudio.google.com/docs/models/gemini-decision-2`
- **How It Works & UI Differences (CRITICAL)**:
  - **No standard Playground chat/prompt box and no Run settings controls** (no `System instructions`, `Thinking level`, `Tools`, `Temperature`, or `Maximum output tokens`).
  - The center view displays a showcase carousel of bundled apps (`Gemini Decisions API Playground`, `Doorstep Parcels QA`, `Speed Sketch`, `Parking Bench Table Top Puzzle`, `Find the Zoo Keeper`).
  - **Requires a Paid API Key**: Even though `gemini-decision-2` has no `Paid` badge in the Model Selector, opening `"Gemini Decisions API Playground"` immediately requires `"Link a paid API key"` / billing setup. Do NOT attempt free Playground runs on it; inform the user a paid API key (or Decisions API integration) is required.
- **Core Use Cases**:
  - **Yes/No Verification & QA**: Checking images, videos, audio, PDFs, or text against pass/fail criteria (e.g., delivery verification, visual QA, content/policy moderation).
  - **Fast Routing & Classification**: Multi-choice routing of requests/files to the right workflow or model with calibrated confidence and zero output token latency.
  - **Rubric Scoring & Evaluation**: Grading/scoring multimodal outputs against a defined rubric.

---

## Fast Execution & Download Recipe
1. Navigate directly via `https://aistudio.google.com/prompts/new_chat?model=<model-id>` — never waste a turn clicking through `/apps`.
2. Adjust `Run settings` (`Aspect ratio`, `Resolution`, `Background`, `Video task`, etc.) — **for Angular Material `mat-select` dropdowns, click the parent wrapper `combobox.locator('..')`**, wait for `getByRole('option').first()`, select the option, or press `Escape` to close.
3. Fill `getByRole('textbox', { name: 'Enter a prompt' })` directly (ignore any seasonal `"Hide frozen lake"` overlay button) and trigger `Ctrl+Enter` or click `button "Run"`.
4. **Wait deterministically**: While generating, `Run` turns into `getByRole('button', { name: 'Stop' })`. Wait for `Stop` to become hidden.
   - Verified benchmark: `Nano Banana 2 Lite` finishes in **~6 seconds**.
5. **Output & Download**:
   - Locate `getByRole('img', { name: /Generated Image/i })` (or video output element) and verify `toolbar "Response actions"`.
   - Hover the image to reveal inline `button "Download"` and `button "View full image"`, OR click the image to open the lightbox (`button "Download"`).
   - **Download Gotcha**: Because downloads may run via client-side `blob:`/`data:` links, do not block indefinitely on Playwright `waitForEvent('download')` without a short timeout/fallback.
6. **Dismiss overlays** (`System instructions` drawer, image lightbox) reliably with `Escape`.

---

## Known Gotchas
- Clicking `getByRole('combobox', ...)` directly throws `no_own_hit_point` → always click `combobox.locator('..')`.
- Use `getByRole('main')` instead of CSS `main` (some views use `[role="main"]` without a `<main>` tag).
- Model selection category filters (`All`, `Gemini`, `Audio`, etc.) are `role="button"`, not `role="tab"`.
- In `/generate-speech`:
  - Clicking/hovering `Run` leaves `div.mat-mdc-tooltip-surface` over `button "Download"` (`ELEMENT_OCCLUDED`) → move mouse away (`page.mouse.move(500, 100)`) before clicking `Download`.
  - `button "Download"` is `[disabled]` until streaming ends → wait for `button "Stop"` to detach first.
  - Clicking `button "Expand or collapse Model settings"` may require `{ force: true }`.
  - `Speaker settings` drawer hides `role="main"` and `Close panel` can scroll offscreen → press `Escape` to close reliably.
- `gemini-decision-2` (`Explore > Decisions`) has no free Playground prompt box or Run settings — its bundled `Gemini Decisions API Playground` app requires linking a paid API key / billing.
- Do NOT trigger `Paid`-labeled models (`genie-4`, `gemini-4-carbon`, `antigravity-preview-09-2026`) without explicit user confirmation.
- On cold load of `/apps`, sidebar buttons can briefly no-op before hydration finishes — direct URL navigation completely avoids this.
