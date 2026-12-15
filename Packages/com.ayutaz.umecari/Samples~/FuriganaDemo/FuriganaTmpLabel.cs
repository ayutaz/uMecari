// Optional TextMeshPro integration. TextMeshPro is NOT a dependency of uMecari or of this
// sample: this file compiles to nothing unless you
//   1. add the scripting define symbol UMECARI_TMP (Project Settings > Player > Scripting Define Symbols), and
//   2. add "Unity.TextMeshPro" to the references of UMecari.Samples.FuriganaDemo.asmdef.
// Unity 6 ships TextMeshPro inside the com.unity.ugui package (assembly "Unity.TextMeshPro").
#if UMECARI_TMP
using System.Collections.Generic;
using TMPro;
using UMecari;
using UnityEngine;

namespace UMecari.Samples.Furigana
{
    /// <summary>
    /// Puts furigana on a TextMeshPro text using <see cref="FuriganaBuilder.ToTmpRichText"/>.
    /// The ruby is a rich-text approximation (&lt;voffset&gt; / &lt;size&gt; / &lt;space&gt;), not real ruby layout.
    /// </summary>
    [RequireComponent(typeof(TMP_Text))]
    [AddComponentMenu("uMecari/Samples/Furigana TMP Label")]
    public sealed class FuriganaTmpLabel : MonoBehaviour
    {
        [SerializeField, Range(30f, 80f)] float rubySizePercent = 50f;
        [SerializeField, Range(0.5f, 1.5f)] float rubyOffsetEm = 1f;
        [SerializeField, Range(100f, 250f)] float lineHeightPercent = 150f;

        TMP_Text _text;

        void Awake() => _text = GetComponent<TMP_Text>();

        /// <summary>Shows the result of a readings-model analysis with furigana.</summary>
        public void SetResult(MecariAnalysisResult result, FuriganaOptions options = null)
        {
            List<FuriganaSegment> segments = FuriganaBuilder.Build(result, options);
            SetSegments(segments);
        }

        public void SetSegments(IReadOnlyList<FuriganaSegment> segments)
        {
            if (_text == null) _text = GetComponent<TMP_Text>();
            _text.richText = true;
            _text.text = FuriganaBuilder.ToTmpRichText(segments, rubySizePercent, rubyOffsetEm, lineHeightPercent);
        }
    }
}
#endif
