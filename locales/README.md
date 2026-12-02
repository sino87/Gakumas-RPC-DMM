# Translation

Translate the part you want to contribute to:

| Directory | Text |
| --- | --- |
| `activity/` | Fixed phrases shown in Discord activity |
| `app/` | Tray, setup, notifications, and other application text |

The directories can support different languages. You can add an activity translation without translating the application UI. If one directory lacks the selected language, that part uses English.

To add a language:

1. Copy `en.json` from the relevant directory and name the copy after the language code, such as `ja.json`.
2. Set `nativeName` to the language's name in that language.
3. Translate values in `strings`. Keep keys and placeholders such as `{name}` and `{count}` unchanged.

Names, headings, song titles, and credits acquired from the game are displayed as acquired; they do not belong in these dictionaries.

Validate from the repository root with the .NET SDK specified in `global.json`:

```powershell
dotnet run --project tools/ValidateLocales -- locales
```
