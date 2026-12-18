namespace Toykhan.Hattat.UnicodeGen;

/// <summary>
/// The names of property values from PropertyValueAliases.txt. A line is "property ; short name ; long name ; more
/// aliases"; the data files use short or long names, depending on the file and on whether the line is a data line or a
/// "@missing" line, so every name has to be resolved here.
/// </summary>
internal sealed class ValueAliases
{
    private readonly Dictionary<string, List<string[]>> rows = new(StringComparer.Ordinal);

    private ValueAliases()
    {
    }

    public static ValueAliases Parse(string name, string text)
    {
        var aliases = new ValueAliases();
        var lines = text.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            var comment = line.IndexOf('#');
            var data = (comment >= 0 ? line[..comment] : line).Trim();
            if (data.Length == 0)
            {
                continue;
            }

            var fields = data.Split(';');
            if (fields.Length < 3)
            {
                throw GenerationException.CannotRun($"{name} line {i + 1}: cannot read '{lines[i].Trim()}'");
            }

            for (var f = 0; f < fields.Length; f++)
            {
                fields[f] = fields[f].Trim();
            }

            if (!aliases.rows.TryGetValue(fields[0], out var list))
            {
                list = [];
                aliases.rows[fields[0]] = list;
            }

            list.Add(fields[1..]);
        }

        return aliases;
    }

    /// <summary>The values of a property, each as its names: the short name first, then the long name and aliases.</summary>
    public IReadOnlyList<string[]> Values(string property)
    {
        if (!rows.TryGetValue(property, out var list))
        {
            throw GenerationException.CannotRun($"PropertyValueAliases.txt has no values for the property {property}");
        }

        return list;
    }

    /// <summary>The short names of a property's values.</summary>
    public IEnumerable<string> ShortNames(string property) => Values(property).Select(row => row[0]);

    /// <summary>Every name of every value of the property (short, long and aliases), mapped to the short name.</summary>
    public Dictionary<string, string> NamesToShort(string property)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in Values(property))
        {
            foreach (var name in row)
            {
                // The short and the long name of a value can be the same (H2, JL); two values cannot share a name.
                if (map.TryGetValue(name, out var existing) && !string.Equals(existing, row[0], StringComparison.Ordinal))
                {
                    throw GenerationException.CannotRun($"PropertyValueAliases.txt: the name {name} is used for two values of {property}");
                }

                map[name] = row[0];
            }
        }

        return map;
    }
}
