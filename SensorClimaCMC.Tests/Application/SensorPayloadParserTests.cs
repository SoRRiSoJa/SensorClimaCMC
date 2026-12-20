using Bogus;
using SensorClimaCMC.Application.Ingestion;
using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Tests.Fakers;

namespace SensorClimaCMC.Tests.Application;

public class SensorPayloadParserTests
{
    [Fact]
    public void Aceita_payload_exato_do_firmware()
    {
        var result = SensorPayloadParser.Parse("sensors.readings.1", """{"Description":"BME280 - ESCRITORIO","Type":1,"Value":25.45}""");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Description.ShouldBe("BME280 - ESCRITORIO");
        result.Value.Type.ShouldBe(SensorReadingType.Temperature);
        result.Value.Value.ShouldBe(25.45m);
    }

    [Fact]
    public void Aceita_Value_como_string_formato_antigo_e_campos_em_minusculas()
    {
        var result = SensorPayloadParser.Parse("sensors/readings/2", """{"description":"HDC1080 - SALA","type":"2","value":"60.30"}""");

        result.IsSuccess.ShouldBeTrue();
        result.Value.Type.ShouldBe(SensorReadingType.Humidity);
        result.Value.Value.ShouldBe(60.30m);
    }

    [Fact]
    public void Usa_tipo_do_topico_quando_payload_nao_traz_Type()
    {
        var result = SensorPayloadParser.Parse("sensors.readings.6", """{"Description":"CCS811 - SALA","Value":812}""");
        result.Value.Type.ShouldBe(SensorReadingType.ECO2);
    }

    [Theory]
    [InlineData("""{"Description":"BME280 - X","Type":1,"Value":nan}""", "Message.InvalidJson")]
    [InlineData("""{"Description":"BME280 - X","Type":1,"Value":"nan"}""", "Reading.InvalidValue")]
    [InlineData("""{"Type":1,"Value":20}""", "Message.MissingField")]
    [InlineData("""{"Description":"BME280 - X","Type":1}""", "Message.MissingField")]
    [InlineData("""{"Description":"BME280 - X","Type":5,"Value":1}""", "Reading.UnknownType")]
    [InlineData("""[1,2,3]""", "Message.InvalidJson")]
    [InlineData("", "Message.EmptyPayload")]
    public void Rejeita_payloads_invalidos(string payload, string expectedCode)
    {
        var topic = payload.Contains("\"Type\":5") ? "sensors.readings.5" : "sensors.readings.1";
        SensorPayloadParser.Parse(topic, payload).Error.Code.ShouldBe(expectedCode);
    }

    [Fact]
    public void Rejeita_tipo_divergente_entre_topico_e_payload() =>
        SensorPayloadParser.Parse("sensors.readings.2", """{"Description":"BME280 - X","Type":1,"Value":20}""")
            .Error.Code.ShouldBe("Message.TopicTypeMismatch");

    [Theory]
    [InlineData("sensors/readings/7", 7)]
    [InlineData("sensors.readings.3", 3)]
    [InlineData("sensors/readings/", null)]
    [InlineData("outro/topico", null)]
    public void Extrai_tipo_do_topico(string topic, int? expected) =>
        SensorPayloadParser.TypeFromTopic(topic).ShouldBe(expected);

    [Fact]
    public void Mensagens_geradas_como_o_firmware_sao_sempre_aceitas()
    {
        Randomizer.Seed = new Random(42);
        foreach (var msg in TestData.Messages.Generate(200))
        {
            var result = SensorPayloadParser.Parse(msg.RoutingKey, msg.Json);
            result.IsSuccess.ShouldBeTrue(msg.Json);
            result.Value.Type.ShouldBe(msg.Type);
            result.Value.Value.ShouldBe(msg.Value);
        }
    }
}
