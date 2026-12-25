# Japanese Localization Export

Use Localization 1.5.8 with a configured String Table collection. Keep a backup of your project and tables. The sample reads Japanese tables. It never writes translations or Addressables settings.

1. Import **Japanese Localization Export**. Choose **Tools > uMecari > Localization** and select a Japanese table. Save a new CSV.
2. Open that CSV in **Tools > uMecari > Scenario**. Use the exported `id`, `locale` and `text` columns. Keep IDs as strings. The part after the slash may exceed JavaScript's safe integer range.
3. Generate and review readings. Choose **Parentheses** and export **JSON Lines**. Import the result as a UTF-8 `.txt` TextAsset.
4. In a game using the same collection and locales, copy only this sample's **Runtime** folder if uMecari is absent. Attach **LocalizedDialogue** to an active GameObject. Assign the TextAsset, paste the complete collection GUID/entry ID into **Entry Id**, then set **Player Name** and **Fallback Text**. Include the tables and locales in your Addressables build.
5. Change the selected locale through Localization. Call `Refresh()` on the main thread after editing fields or retrying a failed load. Bind `Text` to a plain text label with rich text disabled. The built-in demonstration uses IMGUI. Check `Status` for loading, translation, ruby or recovery information.

The sample checks the resolved table, locale, entry and exact source text. A key rename preserves the ID. A changed ID needs a new export. A different locale reached by fallback uses its own translation. No ruby is projected into that text. Smart entries support either `{playerName}` or `{0}` as a single string argument. Complex formats use Localization's result when available. Formatting failures keep the configured fallback. Never feed the result back to Smart Format. This example handles a local TextAsset and one label. It does not configure remote catalogs, render rich tags or implement translation write-back.

Removing Localization disables the guarded assemblies. Remove any attached sample components first to avoid missing scripts in saved scenes. Preserve any customized copies.
