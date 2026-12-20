using SensorClimaCMC.Domain.Entities;
using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Tests.Fakers;

namespace SensorClimaCMC.Tests.Domain;

public class SensorTests
{
    [Theory]
    [InlineData("BME280 - ESCRITORIO", SensorModel.BME280, "ESCRITORIO")]
    [InlineData("HDC1080 - SALA DE ESTAR", SensorModel.HDC1080, "SALA DE ESTAR")]
    [InlineData("ccs811-QUARTO", SensorModel.CCS811, "QUARTO")]
    [InlineData("DHT22 - JARDIM", SensorModel.Unknown, "JARDIM")]
    [InlineData("SOZINHO", SensorModel.Unknown, null)]
    public void Create_extrai_modelo_e_local_da_descricao_do_firmware(string name, SensorModel model, string? location)
    {
        var result = Sensor.Create(name, TestData.Now);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Model.ShouldBe(model);
        result.Value.Location.ShouldBe(location);
        result.Value.IsActive.ShouldBeTrue();
        result.Value.Id.Version.ShouldBe(7);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_rejeita_nome_vazio(string name) =>
        Sensor.Create(name, TestData.Now).Error.Code.ShouldBe("Sensor.NameRequired");

    [Fact]
    public void Create_rejeita_nome_longo() =>
        Sensor.Create(new string('x', Sensor.NameMaxLength + 1), TestData.Now).Error.Code.ShouldBe("Sensor.NameTooLong");

    [Fact]
    public void Update_altera_dados_e_registra_data()
    {
        var sensor = TestData.NewSensor();
        var later = TestData.Now.AddHours(1);

        var result = sensor.Update("  BME280 - SALA ", "SALA", isActive: false, later);

        result.IsSuccess.ShouldBeTrue();
        sensor.Name.ShouldBe("BME280 - SALA");
        sensor.Location.ShouldBe("SALA");
        sensor.IsActive.ShouldBeFalse();
        sensor.UpdatedAt.ShouldBe(later);
    }

    [Fact]
    public void RegisterReading_nunca_retrocede_a_ultima_leitura()
    {
        var sensor = TestData.NewSensor();
        sensor.RegisterReading(TestData.Now.AddMinutes(5));
        sensor.RegisterReading(TestData.Now.AddMinutes(1));

        sensor.LastReadingAt.ShouldBe(TestData.Now.AddMinutes(5));
    }
}
