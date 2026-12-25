#nullable enable
using System;
using System.Threading;
using System.Threading.Tasks;

namespace UMecari
{
    /// <summary>Opt-in raw data for the extended native candidate. Does not alter the default catalog.</summary>
    public enum MecariOptionalModel { Tenji, Whitespace, PronAligner, ForeignToKana, Readings, ReadingsPitch, Prons, PronsPitch }

    public static class MecariOptionalModels
    {
        private static MecariModelSpec Spec(MecariOptionalModel asset)
        {
            var (file, length, hash) = asset switch
            {
                MecariOptionalModel.Readings => ("mecari_readings.bin", 17814192, "136fd0e0f759f86e44c90d97f07d3d6694405985ef401460b34ff13cc86068b3"),
                MecariOptionalModel.ReadingsPitch => ("mecari_readings_pitch.bin", 29896240, "dd09fba8916d40eff1c0690c7c7e76ed352d993841f28f48bd176e2d527f61ea"),
                MecariOptionalModel.Prons => ("mecari_prons.bin", 17806848, "f9f5d9151098537258e5b6f6f7287a9bba045c537b25f6841f155aab254cea63"),
                MecariOptionalModel.PronsPitch => ("mecari_prons_pitch.bin", 31335104, "68955f7727927082857a9aa70e67cd40dfe916f0de6379a8996146db7a1031b9"),
                MecariOptionalModel.Tenji => ("mecari_tenji.bin", 15419296, "bffd8bcc0a4df0cf92d6f44b0c5e5b206e4fd532e7f493dc8912e54eb28a7125"),
                MecariOptionalModel.Whitespace => ("ja_tenji_whitespace.bin", 2392672, "8affe6b4b2e150c27d2a253635d698f6243c747f01b5fb174559274674f494ed"),
                MecariOptionalModel.PronAligner => ("mecari_pron_aligner.bin", 556696, "f6a09e04b7f64de71424ea3ba7734a7b0a1ebd7dbe18495ff9d0befc42463918"),
                MecariOptionalModel.ForeignToKana => ("mecari_foreign_to_kana.bin", 1885512, "1e84189d7b74b5e32adafb0ef6f60ec3cc80fa18324a8b7f3c72a2b59c6d758a"),
                _ => throw new ArgumentOutOfRangeException(nameof(asset))
            };
            bool space = asset == MecariOptionalModel.Whitespace;
            string release = space ? "models-20261222" : "models-20261223";
            string repo = space ? "tenji" : "mecari";
            if (Enum.TryParse(asset.ToString(), out MecariModel model))
            {
                var legacy = MecariModelCatalog.Get(model);
                return new MecariModelSpec(model, legacy.Name, file, hash, length,
                    $"https://github.com/google/{repo}/releases/download/{release}/{file}", release,
                    legacy.PronType, legacy.HasPitchAccent, false);
            }
            // Private resolver key. Never expose auxiliary files as analysis engines.
            return new MecariModelSpec(MecariModel.Tenji, asset.ToString(), file, hash, length,
                $"https://github.com/google/{repo}/releases/download/{release}/{file}", release,
                MecariPronType.Unknown, false, false);
        }

        private static MecariModelManager Manager(MecariOptionalModel asset, MecariModelManager? source)
        {
            source ??= MecariModelManager.Default;
            var spec = Spec(asset);
            return new MecariModelManager(source.CacheDirectory, source.Downloader, _ => spec)
            {
                OfflineMode = source.OfflineMode,
                AlwaysVerify = true,
                MaxRetries = source.MaxRetries
            };
        }

        /// <summary>Expected file digest for offline verification and export provenance.</summary>
        public static string GetSha256(MecariOptionalModel asset) => Spec(asset).Sha256;

        public static Task<string> EnsureAsync(MecariOptionalModel asset, MecariModelManager? manager = null,
            CancellationToken cancellationToken = default) =>
            Manager(asset, manager).EnsureModelAsync(Spec(asset).Model, cancellationToken: cancellationToken);

        public static bool Delete(MecariOptionalModel asset, MecariModelManager? manager = null) =>
            Manager(asset, manager).Delete(Spec(asset).Model);

        public static string PathFor(MecariOptionalModel asset, MecariModelManager? manager = null) =>
            Manager(asset, manager).GetModelPath(Spec(asset).Model);
    }
}
