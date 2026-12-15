# QBDrumMap language packs

Additional languages are distributed separately from the built-in English/Japanese main application ZIP as a single combined 7-language pack ZIP, and are loaded at runtime from the `Languages/` directory under the application folder.

Supported additional language packs (7 languages):

- `de-DE` (German) — `de.png`
- `es-ES` (Spanish) — `es.png`
- `fr-FR` (French) — `fr.png`
- `ko-KR` (Korean) — `kr.png`
- `pt-BR` (Portuguese, Brazil) — `br.png`
- `zh-CN` (Chinese, Simplified) — `cn.png`
- `zh-TW` (Chinese, Traditional) — `tw.png`

## Directory layout

Create one directory per culture code under `Languages/`, for example:

```text
Languages/
  de-DE/
    QBDrumMap.Resources.resx
    de.png
    Manual/
      index.html
      intro.html
      ...
```

- `QBDrumMap.Resources.resx` contains UI and message strings. Missing keys fall back to the built-in resources.
- The optional flag image uses the lowercase ISO 3166-1 alpha-2 region code from the culture name, such as `de.png` for `de-DE`.
- `Manual/` contains the localized HTML user guide (13 pages). Stylesheets, scripts, and English UI screenshots are referenced from the main application's `Resources/Document/Manual/` directory, so keep the application's `Resources/` folder intact.

## Install

1. Close QBDrumMap if it is running.
2. Extract the combined language pack ZIP and copy only the `<culture-code>/` folder(s) you need into `Languages/` under the application folder (for example, `Languages/de-DE/`).
3. Start QBDrumMap and select the language on the **Setting** page.

**Migrating settings from the WPF version:** If your migrated `Setting.toml` specifies an additional language, place the language pack matching your Avalonia version in `Languages/<culture-code>/` **before the first start**. Otherwise, the language is replaced with English (`en-US`) and saved that way.

## Update

1. Close QBDrumMap.
2. Replace the existing `Languages/<culture-code>/` folder with the updated language pack folder.
3. Start QBDrumMap.

## Remove

1. Close QBDrumMap.
2. Delete the `Languages/<culture-code>/` folder you no longer need.
3. On the next start, if the removed language was selected, QBDrumMap falls back to English (`en-US`) and shows a notice.

## Validation rules

- Directories without any `.resx` file are ignored.
- A pack whose `.resx` files contain no translation data at all is disabled with a warning, and so is a pack with an invalid `.resx` file.
- The codes of the built-in languages (`en-US` and `ja-JP`, case-insensitive) cannot be used for a language pack.
