using SensorClimaCMC.Domain.Entities;
using SensorClimaCMC.Domain.Entities.Firmware;
using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Tests.Fakers;

namespace SensorClimaCMC.Tests.Domain;

public class ReadingTests
{
    [Fact]
    public void Pressao_em_Pascal_e_normalizada_para_hPa_e_valor_original_preservado()
    {
        var sensor = TestData.NewSensor(SensorModel.BME280);

        var reading = Reading.Create(sensor, SensorReadingType.Pressure, 101325.42m, TestData.Now).Value;

        reading.Value.ShouldBe(1013.2542m);
        reading.RawValue.ShouldBe(101325.42m);
    }

    [Fact]
    public void Pressao_ja_em_hPa_nao_e_convertida()
    {
        var reading = Reading.Create(TestData.NewSensor(), SensorReadingType.Pressure, 1013.25m, TestData.Now).Value;

        reading.Value.ShouldBe(1013.25m);
        reading.RawValue.ShouldBeNull();
    }

    [Theory]
    [InlineData(SensorModel.HDC1080, SensorReadingType.Pressure)]
    [InlineData(SensorModel.CCS811, SensorReadingType.Temperature)]
    [InlineData(SensorModel.BME280, SensorReadingType.ECO2)]
    public void Rejeita_tipo_que_o_modelo_nao_publica(SensorModel model, SensorReadingType type)
    {
        var result = Reading.Create(TestData.NewSensor(model), type, 10m, TestData.Now);

        result.IsFailure.ShouldBeTrue();
        result.Error.Code.ShouldBe("Reading.TypeNotSupported");
    }

    [Theory]
    [InlineData(SensorReadingType.Temperature, 300)]
    [InlineData(SensorReadingType.Humidity, -5)]
    [InlineData(SensorReadingType.Pressure, 10)]
    public void Rejeita_valor_fisicamente_impossivel(SensorReadingType type, decimal value) =>
        Reading.Create(TestData.NewSensor(SensorModel.BME280), type, value, TestData.Now).Error.Code.ShouldBe("Reading.OutOfRange");

    [Fact]
    public void Snapshot_Bme280Data_usa_a_leitura_mais_recente_de_cada_tipo()
    {
        var sensor = TestData.NewSensor(SensorModel.BME280);
        Reading R(SensorReadingType t, decimal v, int minute) => Reading.Create(sensor, t, v, TestData.Now.AddMinutes(minute)).Value;

        var data = Bme280Data.FromReadings([
            R(SensorReadingType.Temperature, 20m, 0),
            R(SensorReadingType.Temperature, 22m, 2),
            R(SensorReadingType.Humidity, 55m, 1),
            R(SensorReadingType.Pressure, 101000m, 1)
        ]);

        data.Available.ShouldBeTrue();
        data.Temperature.ShouldBe(22m);
        data.Humidity.ShouldBe(55m);
        data.Pressure.ShouldBe(1010m);
        data.Altitude.ShouldBeNull();
        data.ReadAt.ShouldBe(TestData.Now.AddMinutes(2));
    }

    [Fact]
    public void Snapshot_sem_leituras_fica_indisponivel()
    {
        var data = Ccs811Data.FromReadings([]);
        data.Available.ShouldBeFalse();
        data.ECO2.ShouldBeNull();
    }
}
