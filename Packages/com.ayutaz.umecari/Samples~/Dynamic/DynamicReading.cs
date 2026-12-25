using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UMecari;

namespace UMecari.Samples
{
    public sealed class DynamicReading : MonoBehaviour
    {
        public string text = "今日、本を読む";
        string previous, display, status;
        int generation;
        CancellationTokenSource lifetime, request;
        Task<MecariAnalyzer> loading;
        GUIStyle label;

        void OnEnable()
        {
            lifetime = new CancellationTokenSource();
            previous = null;
            status = "";
            loading = null;
        }

        void Update()
        {
            bool composing = false;
#if ENABLE_LEGACY_INPUT_MANAGER
            composing = !string.IsNullOrEmpty(Input.compositionString);
#endif
            if (text == previous && !composing) return;
            generation++;
            request?.Cancel();
            display = text;
            previous = null;
            status = "";
            if (composing) return;
            previous = text;
            if (!string.IsNullOrEmpty(text)) Refresh(text, generation);
        }

        async void Refresh(string value, int version)
        {
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            request = cancel;
            try
            {
                status = "Preparing readings…";
                loading ??= MecariAnalyzer.CreateAsync(MecariModel.Readings, cancellationToken: lifetime.Token);
                var analyzer = await loading;
                var result = await analyzer.AnalyzeAsync(value, cancel.Token);
                if (generation != version || cancel.IsCancellationRequested) return;
                display = RubyBuilder.ToParenthesized(RubyBuilder.Build(result));
                status = "";
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                if (version == generation) status = e.GetType().Name + " • Check Model Manager and retry";
            }
            finally { if (request == cancel) request = null; }
        }

        async void OnDisable()
        {
            generation++;
            var pending = loading;
            loading = null;
            lifetime?.Cancel();
            lifetime?.Dispose();
            if (pending == null) return;
            try { (await pending).Dispose(); }
            catch (Exception) { /* Initialization failed or was cancelled. No handle was returned. */ }
        }

        void OnGUI()
        {
            label ??= new GUIStyle(GUI.skin.label) { richText = false };
            text = GUILayout.TextField(text);
            GUILayout.Label(display ?? text, label);
            GUILayout.Label(status ?? "", label);
            if (GUILayout.Button("Retry"))
            {
                if (loading != null && (loading.IsFaulted || loading.IsCanceled)) loading = null;
                previous = null;
            }
        }
    }
}
