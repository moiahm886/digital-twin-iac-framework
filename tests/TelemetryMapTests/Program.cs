// Tests for TelemetryMap.cs. Needs no Azure and no NuGet packages.
// Run from the repository root: dotnet run --project tests/TelemetryMapTests
using System.Text.Json;

// Two domains use the field "temperature" for different twin properties.
const string SharedFieldMap = """
    {"rules":[
      {"sensor":"tempSensor{i}","fields":["temperature"],
       "patch":{"currentTemperature":"temperature"}},
      {"sensor":"bodyTempSensor{i:03d}","fields":["temperature"],
       "patch":{"currentBodyTemperature":"temperature"}}
    ]}
    """;

// The map built from the real manifests.
var realMap = File.ReadAllText("digital-twins/scripts/build/telemetry-map.json");

var failures = 0;

Check("building temperature", SharedFieldMap, "tempSensor101", """{"temperature":21.5}""", "currentTemperature=21.5");
Check("body temperature, same field", SharedFieldMap, "bodyTempSensor001", """{"temperature":36.6}""", "currentBodyTemperature=36.6");

Check("real: temperature", realMap, "tempSensor101", """{"temperature":21.5}""", "currentTemperature=21.5");
Check("real: large index", realMap, "tempSensor12100", """{"temperature":21.5}""", "currentTemperature=21.5");
Check("real: co2", realMap, "co2Sensor101", """{"co2ppm":450}""", "currentCO2ppm=450");
Check("real: battery", realMap, "batterySensor001", """{"batteryPercent":80}""", "currentChargePercentage=80");
Check("real: gps", realMap, "gpsSensor001", """{"latitude":58.4,"longitude":26.7}""", "currentLatitude=58.4,currentLongitude=26.7");
Check("real: heart rate", realMap, "hrSensor001", """{"bpm":72}""", "currentBPM=72");
Check("real: blood pressure", realMap, "bpSensor001", """{"systolic":118,"diastolic":78}""", "currentDiastolic=78,currentSystolic=118");

Check("rejected: undeclared sensor", realMap, "unknownSensor1", """{"temperature":20}""", null);
Check("rejected: no index", realMap, "tempSensor", """{"temperature":20}""", null);
Check("rejected: extra text in id", realMap, "tempSensor101x", """{"temperature":20}""", null);
Check("rejected: missing field", realMap, "bpSensor001", """{"systolic":118}""", null);
Check("rejected: another sensor's field", realMap, "tempSensor101", """{"co2ppm":400}""", null);
Check("rejected: not a number", realMap, "tempSensor101", """{"temperature":"hot"}""", null);

try
{
    TelemetryMap.Parse("""{"rules":[{"fields":["bpm"],"patch":{"currentBPM":"bpm"}}]}""");
    Report("old map format is refused", false, "it was accepted");
}
catch (InvalidOperationException) { Report("old map format is refused", true, ""); }

Console.WriteLine(failures == 0 ? "\nAll passed." : $"\n{failures} failed.");
return failures == 0 ? 0 : 1;

void Check(string name, string map, string sensorId, string message, string? expected)
{
    using var doc = JsonDocument.Parse(message);
    var updates = TelemetryMap.Parse(map).Resolve(sensorId, doc.RootElement);
    var actual = updates is null ? null : string.Join(",", updates
        .OrderBy(u => u.Key, StringComparer.Ordinal)
        .Select(u => FormattableString.Invariant($"{u.Key}={u.Value}")));
    Report(name, actual == expected, $"expected {expected ?? "no match"}, got {actual ?? "no match"}");
}

void Report(string name, bool passed, string detail)
{
    if (!passed) failures++;
    Console.WriteLine(passed ? $"PASS  {name}" : $"FAIL  {name}: {detail}");
}
