using System.Text.Json;
using System.Text.RegularExpressions;

/// <summary>
/// Resolves an incoming message to the twin properties it updates, using the
/// merged telemetry map produced from the domain manifests. Loaded once per
/// worker process. Contains no domain names.
/// </summary>
public sealed class TelemetryMap
{
    public sealed record Rule(Regex Sensor, string[] Fields, Dictionary<string, string> Patch);

    private readonly Rule[] _rules;

    private TelemetryMap(Rule[] rules) => _rules = rules;

    public static TelemetryMap FromEnvironment()
    {
        var raw = Environment.GetEnvironmentVariable("TELEMETRY_MAP");
        if (string.IsNullOrWhiteSpace(raw))
            throw new InvalidOperationException(
                "TELEMETRY_MAP app setting is missing. Run build-telemetry-map.py.");

        return Parse(raw);
    }

    public static TelemetryMap Parse(string raw)
    {
        using var doc = JsonDocument.Parse(raw);
        var rules = new List<Rule>();

        foreach (var r in doc.RootElement.GetProperty("rules").EnumerateArray())
        {
            if (!r.TryGetProperty("sensor", out var sensor))
                throw new InvalidOperationException(
                    "TELEMETRY_MAP has a rule without a sensor pattern. Rebuild it with build-telemetry-map.py.");

            var fields = r.GetProperty("fields")
                          .EnumerateArray()
                          .Select(f => f.GetString()!)
                          .ToArray();

            var patch = new Dictionary<string, string>();
            foreach (var p in r.GetProperty("patch").EnumerateObject())
                patch[p.Name] = p.Value.GetString()!;

            rules.Add(new Rule(ToRegex(sensor.GetString()!), fields, patch));
        }

        return new TelemetryMap(rules.ToArray());
    }

    /// <summary>
    /// Turns an idPattern from a manifest, such as tempSensor{i} or
    /// hrSensor{i:03d}, into an exact match on the twin id.
    /// </summary>
    private static Regex ToRegex(string idPattern)
    {
        var parts = Regex.Split(idPattern, @"\{i(?::[^{}]*)?\}");
        if (parts.Length != 2)
            throw new InvalidOperationException(
                $"idPattern '{idPattern}' must contain {{i}} exactly once.");

        return new Regex(
            @"\A" + Regex.Escape(parts[0]) + "[0-9]+" + Regex.Escape(parts[1]) + @"\z",
            RegexOptions.CultureInvariant);
    }

    /// <summary>
    /// Returns the property/value pairs this message updates, or null if no
    /// rule matches. The sensor id selects the rule, so two domains can use the
    /// same field name. The rule's fields must all be present and numeric.
    /// </summary>
    public List<KeyValuePair<string, double>>? Resolve(string sensorId, JsonElement message)
    {
        foreach (var rule in _rules)
        {
            if (!rule.Sensor.IsMatch(sensorId))
                continue;

            if (!rule.Fields.All(f => message.TryGetProperty(f, out var v)
                                      && v.ValueKind == JsonValueKind.Number))
                continue;

            var updates = new List<KeyValuePair<string, double>>(rule.Patch.Count);
            foreach (var (property, field) in rule.Patch)
                updates.Add(new(property, message.GetProperty(field).GetDouble()));

            return updates;
        }

        return null;
    }

    public int RuleCount => _rules.Length;
}