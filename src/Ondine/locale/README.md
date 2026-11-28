# Localization

Ondine's interface is translated with gettext, through [wxKit](https://github.com/trypsynth/wxkit)
(see its `docs/translating.md`). The strings are marked in the source with `_()`, `_n()`, `_p()`
and `_pn()`; the build extracts them into a template, and compiles each language's catalog with
`msgfmt` and embeds it in `ondine.exe`. There are no `.resx` files and no `.mo` files in the
repository: `.mo` files are build output.

- `Ondine.pot`: the template, every string to translate. Commit it with the source.
- `<code>/Ondine.po`: one catalog per language (`ru`, `uk`, `fr`, `he`, `de`). English is the
  source language and has none.
- `scripts/Check-Catalogs.ps1`: fails when a supported language has no catalog, or a catalog
  has a fuzzy entry. CI runs it before the build.

The catalogs are named after the gettext domain, `Ondine` (`App.Name`), not after the assembly,
`ondine`; the project file sets `WxKitTranslationDomain` for that.

## Prerequisites

GNU gettext on `PATH`: `winget install mlocati.GetText`. The build needs `msgfmt`; making and
updating catalogs needs `msginit` and `msgmerge`. Without `msgfmt`, wxKit warns and embeds no
catalogs, and Ondine treats that warning as an error, so the build fails rather than ship English
only.

## Extracting the strings

From `src/Ondine`:

```powershell
dotnet build -t:WxKitExtract
```

This rewrites `locale/Ondine.pot`. The extractor reads the source without running it, so pass
`_()` a string literal, with `{0}` placeholders rather than an interpolated string. A comment
starting with `TRANSLATORS:` just above a call reaches the translators. `Engine/` doesn't
reference wxKit: its strings go through `EngineText._()`, which the extractor finds as well.

## Updating the catalogs

After strings change, from `src/Ondine`:

```powershell
dotnet build -t:WxKitUpdateCatalogs
```

This extracts the strings again and merges every catalog with the template through `msgmerge`.
A string that changed keeps its old translation, marked fuzzy; a new string is left untranslated.
Then translate what's new, review each fuzzy entry and remove its `fuzzy` flag, and run
`scripts/Check-Catalogs.ps1`.

## Adding a language

1. Make its catalog from the template, from `src/Ondine`, for example for Polish:

   ```powershell
   msginit --input=locale/Ondine.pot --output-file=locale/pl/Ondine.po --locale=pl --no-translator
   ```

2. In `Ondine.csproj`, add `<WxKitCatalog Include="locale/pl/Ondine.po" Language="pl" />` and
   add the code to `<SatelliteResourceLanguages>`.
3. Add the code to `LanguageList.SupportedCodes` in `Utils/LanguageList.cs`.
   `LanguageListTests` fails until the list and `<SatelliteResourceLanguages>` agree, and
   `Check-Catalogs.ps1` until every listed language has its catalog and its `<WxKitCatalog>`.
4. Translate the catalog, in a text editor or in [Poedit](https://poedit.net/). Every entry must be
   translated: `TranslationCatalogTests` rejects an empty one.
5. Add `installer/Languages/Custom.<code>.isl` (UTF-8 with a BOM) and its line in `[Languages]` of
   `installer/ondine.iss`, after Inno Setup's own messages file for the language.
   `InstallerTests` checks both against `LanguageList.SupportedCodes`.
6. Add `help/<code>/manual.html`; Help, then User manual, and Setup's manual shortcut open it.
7. Add `docs/glossaries/<code>.json` at the repository's root, with the language's fixed terms.

## Rules

- **No fuzzy entries.** wxKit's build, like `msgfmt`, silently leaves a fuzzy entry out, so the
  interface shows English while the catalog looks translated; a fuzzy header loses its
  `Plural-Forms` too. `Check-Catalogs.ps1` rejects both.
- **Keep the placeholders** (`{0}`, `{1}`) of the English text. `msgfmt --check-format` fails the
  build on a lost or added one, since `string.Format` would throw.
- **Keep the accelerators and shortcuts.** A translation keeps exactly one `&` where the English
  has one, and the tab and shortcut after it (`\tCtrl+O`); wxKit's WXKIT1001 to WXKIT1005
  warnings, errors here, fail the build otherwise. A shortcut may use the language's key names,
  such as `Strg+O` in German.
- **Mnemonics are unique** within each menu, each window and each settings tab, in every catalog,
  wxWidgets' stock Apply included, and the main window's controls take no letter of its menu bar.
  `MnemonicTests` checks every language.
- **Follow the glossary.** `docs/glossaries/<code>.json` at the repository's root holds each
  language's fixed terms (torrent, seed, peer, the status words, the units); the manual uses the
  same words.
- **Ukrainian says «папка», never «тека»**, as Ukrainian Windows does. In Russian and Ukrainian,
  a name after a generic noun that doesn't decline with it takes « » quotes: папка «Загрузки»,
  меню «Пуск».
