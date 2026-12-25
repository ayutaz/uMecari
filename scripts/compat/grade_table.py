"""Use uv run --no-project --with pymupdf python scripts/compat/grade_table.py build/grade.pdf"""
import re
import sys
from pathlib import Path
import pymupdf

# MEXT 2017 curriculum, appendix 9. Extracted and regrouped for uMecari.
url = "https://www.mext.go.jp/content/20220614-mxt_kyoiku02-100002607_11.pdf"
text = "\n".join(page.get_text() for page in pymupdf.open(sys.argv[1]))
table = text.split("\n学年別漢字配当表\n")[1]
groups = []
for count in [80, 160, 200, 202, 193, 191]:
    section, table = table.split(f"（{count}字）", 1)
    chars = "".join(re.findall(r"^[一-龯]{2,}$", section, flags=re.MULTILINE))
    if len(chars) != count:
        sys.exit(f"Unexpected count {len(chars)} for {count}")
    groups.append(chars)
if len(set("".join(groups))) != 1026:
    sys.exit("Duplicate kanji")
target = Path("Packages/com.ayutaz.umecari/Runtime/Core/Text/MecariGrades.cs")
target.write_text("""#nullable enable
// Adapted by uMecari from MEXT's 2017 curriculum, appendix 9 (2026-12-25).
// """ + url + """
// https://www.mext.go.jp/b_menu/1351168.htm
namespace UMecari
{
    public static class MecariGrades
    {
        private static readonly string[] Levels =
        {
""" + "".join(f'            "{row}",\n' for row in groups) + """        };

        public static int? LearnedIn(char kanji)
        {
            for (int i = 0; i < Levels.Length; i++)
                if (Levels[i].IndexOf(kanji) >= 0) return i + 1;
            return null;
        }

        public static bool NeedsRuby(string word, int completedGrade)
        {
            if (completedGrade < 0 || completedGrade > 6)
                throw new System.ArgumentOutOfRangeException(nameof(completedGrade));
            foreach (char c in word)
                if ((LearnedIn(c) ?? 7) > completedGrade && RubyBuilder.NeedsRuby(c.ToString(), true))
                    return true;
            for (int i = 0; i + 1 < word.Length; i++)
                if (char.IsSurrogatePair(word, i) && RubyBuilder.NeedsRuby(word.Substring(i, 2), true)) return true;
            return false;
        }
    }
}
""", encoding="utf8", newline="\n")
