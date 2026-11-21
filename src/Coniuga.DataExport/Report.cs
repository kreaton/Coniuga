using System.Text;

namespace Coniuga.DataExport;

/// <summary>Diagnostics for tuning the regular model: which slots deviate, for which verbs.</summary>
public sealed class Report
{
    private readonly Dictionary<VerbClass, (int Total, int Irregular)> _verbs = [];
    private readonly Dictionary<(VerbClass, int, int), List<string>> _slots = [];

    public void Verb(VerbClass cls, bool irregular)
    {
        var (t, i) = _verbs.GetValueOrDefault(cls);
        _verbs[cls] = (t + 1, i + (irregular ? 1 : 0));
    }

    public void Deviation(VerbClass cls, int tense, int person, string verb, string actual, IEnumerable<string> expected)
    {
        var key = (cls, tense, person);
        if (!_slots.TryGetValue(key, out var list)) _slots[key] = list = [];
        list.Add($"{verb}: {actual}  (regular: {string.Join(" / ", expected)})");
    }

    public string Summary()
    {
        var sb = new StringBuilder("Class        verbs  irregular\n");
        foreach (var (cls, (t, i)) in _verbs.OrderBy(x => x.Key))
            sb.AppendLine($"  {cls,-10} {t,6} {i,10}");
        return sb.ToString();
    }

    public string Details()
    {
        var sb = new StringBuilder(Summary()).AppendLine();
        foreach (var ((cls, tense, person), list) in _slots.OrderByDescending(x => x.Value.Count))
        {
            sb.AppendLine($"== {cls} {Tenses.All.First(t => t.Id == tense).Code} p{person}: {list.Count}");
            foreach (var line in list.Take(12)) sb.AppendLine("   " + line);
        }
        return sb.ToString();
    }
}
