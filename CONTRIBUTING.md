# Contributing

Thanks for helping! A few guidelines:

1. **Discuss larger changes first** in an issue.
2. **Build and test** before opening a pull request:
   ```powershell
   dotnet build VoiceSyncX.sln -c Release
   dotnet test tests/VoiceSyncX.Tests
   ```
   Engine tests run automatically when the models are installed (download them once from the
   app's Models tab). Live-audio tests play speech on your speakers and run only with
   `$env:VOICESYNCX_AUDIO_TESTS = "1"`.
3. **No simulated features.** Anything user-visible must be backed by working code and a test.
4. **Licences:** only add dependencies or models whose licence allows free redistribution in an
   MIT application (no non-commercial, no territorial restrictions). Update
   `THIRD_PARTY_NOTICES.md` and pin new model files by SHA-256 in `ModelCatalog`.
5. **Privacy:** never log or persist recognised speech unless the user explicitly opted in.
6. **Design:** keep the UI compact and calm — reuse the styles in `src/VoiceSyncX.App/Themes/Theme.xaml`.
