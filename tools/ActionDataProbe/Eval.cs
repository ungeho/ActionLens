using System.Text;
using System.Text.RegularExpressions;
public static class MacroEval {
  // Minimal evaluator for <if([gnumX op V],a,b)> used in ActionTransient. Unknown macros are kept as-is and counted.
  public static HashSet<string> Unknown = new();
  public static string Eval(string s, int job, int lvl) {
    var sb = new StringBuilder(); int i = 0;
    while (i < s.Length) {
      if (s[i] == '\\' && i + 1 < s.Length) { sb.Append(s[i + 1]); i += 2; continue; }
      if (s[i] == '<') {
        int end = Match(s, i); var tag = s.Substring(i, end - i + 1);
        if (tag.StartsWith("<if(")) { var inner = tag.Substring(4, tag.Length - 6); var parts = Split(inner);
          sb.Append(Eval(Cond(parts[0], job, lvl) ? parts[1] : (parts.Count > 2 ? parts[2] : ""), job, lvl)); }
        else if (tag == "<br>") sb.Append('\n');
        else if (Regex.IsMatch(tag, @"^<(colortype|edgecolortype)\(\d+\)>$")) { }
        else { Unknown.Add(Regex.Replace(tag, @"\(.*", "(")); sb.Append(tag); }
        i = end + 1; continue;
      }
      sb.Append(s[i]); i++;
    }
    return sb.ToString();
  }
  static bool Cond(string c, int job, int lvl) {
    var m = Regex.Match(c, @"^\[gnum(\d+)(==|>=|<=|>|<|!=)(\d+)\]$");
    if (!m.Success) { Unknown.Add("cond:" + c); return false; }
    int n = int.Parse(m.Groups[1].Value), v = int.Parse(m.Groups[3].Value);
    int x = n switch { 68 => job, 72 => lvl, _ => int.MinValue };
    if (x == int.MinValue) { Unknown.Add("gnum" + n); return false; }
    return m.Groups[2].Value switch { "==" => x == v, ">=" => x >= v, "<=" => x <= v, ">" => x > v, "<" => x < v, _ => x != v };
  }
  static int Match(string s, int i) { int d = 0, br = 0; for (int k = i; k < s.Length; k++) { if (s[k] == '\\') { k++; continue; } if (s[k] == '[') { br++; continue; } if (s[k] == ']') { br--; continue; } if (br > 0) continue; if (s[k] == '<') d++; else if (s[k] == '>') { d--; if (d == 0) return k; } } return s.Length - 1; }
  static List<string> Split(string s) { var r = new List<string>(); int d = 0, p = 0, br = 0; for (int k = 0; k < s.Length; k++) { char c = s[k]; if (c == '\\') { k++; continue; } if (c == '[') { br++; continue; } if (c == ']') { br--; continue; } if (br > 0) continue; if (c == '<') d++; else if (c == '>') d--; else if (c == ',' && d == 0 && br == 0) { r.Add(s.Substring(p, k - p)); p = k + 1; } } r.Add(s.Substring(p)); return r; }
}
