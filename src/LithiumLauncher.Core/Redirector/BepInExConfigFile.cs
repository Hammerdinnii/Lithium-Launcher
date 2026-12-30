using System.Text;

namespace LithiumLauncher.Core.Redirector;

public sealed record BepInExSetting(string Section, string Key, string Value);

public static class BepInExConfigFile
{
    public static async Task UpdateAsync(string path, IReadOnlyList<BepInExSetting> settings, CancellationToken cancellationToken = default)
    {
        var existing = File.Exists(path) ? await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false) : "";
        var content = Merge(existing, settings);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, content, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        File.Move(temporary, path, overwrite: true);
    }

    public static bool Contains(string path, IReadOnlyList<BepInExSetting> settings)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        var actual = Read(File.ReadAllText(path));
        return settings.All(setting => actual.TryGetValue((setting.Section, setting.Key), out var value) && value == setting.Value);
    }

    public static string Merge(string existing, IReadOnlyList<BepInExSetting> settings)
    {
        var sections = ParseSections(existing);
        foreach (var setting in settings)
        {
            if (setting.Value.Any(char.IsControl))
            {
                throw new LauncherException($"The value for '{setting.Key}' contains characters that are not allowed.");
            }

            var section = sections.FirstOrDefault(item => item.Name == setting.Section);
            if (section is null)
            {
                section = new Section(setting.Section, []);
                sections.Add(section);
            }

            var line = $"{setting.Key} = {setting.Value}";
            var index = section.Lines.FindIndex(item => TrySplit(item, out var key, out _) && key == setting.Key);
            if (index >= 0)
            {
                section.Lines[index] = line;
            }
            else
            {
                section.Lines.Add(line);
            }
        }

        var output = new StringBuilder();
        foreach (var section in sections)
        {
            if (section.Name is not null)
            {
                output.Append('[').Append(section.Name).Append("]\n\n");
            }

            foreach (var line in section.Lines)
            {
                output.Append(line).Append('\n');
            }

            output.Append('\n');
        }

        return output.ToString().TrimStart('\n');
    }

    public static IReadOnlyDictionary<(string Section, string Key), string> Read(string content)
    {
        var values = new Dictionary<(string, string), string>();
        foreach (var section in ParseSections(content))
        {
            foreach (var line in section.Lines)
            {
                if (section.Name is not null && TrySplit(line, out var key, out var value))
                {
                    values[(section.Name, key)] = value;
                }
            }
        }

        return values;
    }

    private static List<Section> ParseSections(string content)
    {
        var sections = new List<Section>();
        var current = new Section(null, []);
        foreach (var raw in content.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.Trim();
            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                AddIfUseful(sections, current);
                current = new Section(line[1..^1], []);
            }
            else if (line.Length > 0)
            {
                current.Lines.Add(line);
            }
        }

        AddIfUseful(sections, current);
        return sections;
    }

    private static void AddIfUseful(List<Section> sections, Section section)
    {
        if (section.Name is null && section.Lines.Count == 0)
        {
            return;
        }

        var existing = sections.FirstOrDefault(item => item.Name == section.Name);
        if (existing is null)
        {
            sections.Add(section);
        }
        else
        {
            existing.Lines.AddRange(section.Lines);
        }
    }

    private static bool TrySplit(string line, out string key, out string value)
    {
        key = "";
        value = "";
        var separator = line.IndexOf('=');
        if (separator <= 0 || line.StartsWith('#'))
        {
            return false;
        }

        key = line[..separator].Trim();
        value = line[(separator + 1)..].Trim();
        return true;
    }

    private sealed record Section(string? Name, List<string> Lines);
}
