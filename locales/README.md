# Translation

- `activity/`: Fixed text shown in Discord activity
- `app/`: Tray, setup, and notification text

To add a language, copy `en.json` in the relevant directory and name it after the language code, such as `ja.json`. Set `nativeName` to the language's name in that language.

Translate the values in `strings`. Keep keys and placeholder names such as `{name}` and `{count}` unchanged.

After editing, validate from the repository root:

```powershell
dotnet run --project tools/ValidateLocales -- locales
```
