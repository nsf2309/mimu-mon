using System.Text.Json.Serialization;
using MimuMon.Core.Config;
using MimuMon.Core.Models;

namespace MimuMon.Core.Json;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.Unspecified,
    WriteIndented = false,
    DefaultIgnoreCondition = JsonIgnoreCondition.Never)]
[JsonSerializable(typeof(HealthResponse))]
[JsonSerializable(typeof(StatsSnapshot))]
[JsonSerializable(typeof(AppConfig))]
[JsonSerializable(typeof(ErrorBody))]
internal partial class AppJsonContext : JsonSerializerContext
{
}

public sealed class ErrorBody
{
    [JsonPropertyName("error")]
    public string Error { get; init; } = "";
}
