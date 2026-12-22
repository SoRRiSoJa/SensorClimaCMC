using System.Text.Json.Serialization;
using SensorClimaCMC.Infrastructure.External.OpenMeteo;

namespace SensorClimaCMC.Infrastructure.External;

/// <summary>
/// Metadados JSON gerados em compilação para os clientes Refit (Refit 18 usa source generation, sem reflection).
/// Todo tipo lido/escrito pelos clientes externos precisa estar listado aqui.
/// </summary>
[JsonSerializable(typeof(OpenMeteoResponse))]
[JsonSerializable(typeof(string))]
internal sealed partial class ExternalJsonContext : JsonSerializerContext;
