using System.Globalization;
using System.Text.Json;
using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Entities.Firmware;
using SensorClimaCMC.Domain.Enums;

namespace SensorClimaCMC.Application.Ingestion;

/// <summary>
/// Converte o payload MQTT do firmware RemoteSensor em <see cref="SensorReading"/>.
/// Formato: <c>{"Description":"BME280 - ESCRITORIO","Type":1,"Value":25.45}</c>.
/// Tolerante a: nomes de campo em qualquer caixa, Value como número ou string ("25.45"),
/// tipo ausente no payload (usa o do tópico <c>sensors/readings/{type}</c> ou <c>sensors.readings.{type}</c>).
/// </summary>
public static class SensorPayloadParser
{
    private static readonly JsonDocumentOptions Options = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    public static Result<SensorReading> Parse(string? topic, string? payload)
    {
        if (string.IsNullOrWhiteSpace(payload)) return DomainErrors.Message.EmptyPayload;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(payload, Options);
        }
        catch (JsonException ex)
        {
            return DomainErrors.Message.InvalidJson(ex.Message);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return DomainErrors.Message.InvalidJson("o payload deve ser um objeto JSON.");

            if (!TryGetProperty(root, "Description", out var descriptionElement) ||
                descriptionElement.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(descriptionElement.GetString()))
                return DomainErrors.Message.MissingField("Description");

            var topicType = TypeFromTopic(topic);
            int type;
            if (TryGetProperty(root, "Type", out var typeElement))
            {
                if (!TryReadInt(typeElement, out type)) return DomainErrors.Message.MissingField("Type");
                if (topicType is { } t && t != type) return DomainErrors.Message.TopicTypeMismatch(t, type);
            }
            else if (topicType is { } t)
            {
                type = t;
            }
            else
            {
                return DomainErrors.Message.MissingField("Type");
            }

            if (!SensorReadingTypeExtensions.IsDefinedType(type)) return DomainErrors.Reading.UnknownType(type);

            if (!TryGetProperty(root, "Value", out var valueElement)) return DomainErrors.Message.MissingField("Value");
            if (!TryReadDecimal(valueElement, out var value)) return DomainErrors.Reading.InvalidValue;

            return new SensorReading(descriptionElement.GetString()!.Trim(), (SensorReadingType)type, value);
        }
    }

    /// <summary>Último segmento numérico do tópico MQTT (/) ou routing key AMQP (.).</summary>
    public static int? TypeFromTopic(string? topic)
    {
        if (string.IsNullOrWhiteSpace(topic)) return null;
        var last = topic.TrimEnd('/', '.').Split('/', '.').LastOrDefault();
        return int.TryParse(last, NumberStyles.Integer, CultureInfo.InvariantCulture, out var type) ? type : null;
    }

    private static bool TryGetProperty(JsonElement root, string name, out JsonElement value)
    {
        foreach (var property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                value = property.Value;
                return true;
            }
        }
        value = default;
        return false;
    }

    private static bool TryReadInt(JsonElement element, out int value)
    {
        value = 0;
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetInt32(out value),
            JsonValueKind.String => int.TryParse(element.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value),
            _ => false
        };
    }

    private static bool TryReadDecimal(JsonElement element, out decimal value)
    {
        value = 0;
        return element.ValueKind switch
        {
            JsonValueKind.Number => element.TryGetDecimal(out value),
            JsonValueKind.String => decimal.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out value),
            _ => false
        };
    }
}
