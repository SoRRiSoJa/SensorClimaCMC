using SensorClimaCMC.Domain.Entities;
using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Tests.Fakers;

namespace SensorClimaCMC.Tests.Domain;

public class RainGaugeTests
{
    [Theory]
    [InlineData("PLUVIOMETRO - QUINTAL", "QUINTAL")]
    [InlineData("Pluviômetro - TELHADO", "TELHADO")]
    [InlineData("RainGauge - HORTA", "HORTA")]
    public void Descricao_do_firmware_identifica_o_pluviometro(string name, string location)
    {
        var sensor = Sensor.Create(name, TestData.Now).Value;

        sensor.Model.ShouldBe(SensorModel.RainGauge);
        sensor.Location.ShouldBe(location);
        sensor.EffectiveRainMmPerTip.ShouldBe(Sensor.DefaultRainMmPerTip);
    }

    [Fact]
    public void Sensores_que_nao_sao_pluviometro_nao_tem_calibracao() =>
        TestData.NewSensor(SensorModel.BME280).EffectiveRainMmPerTip.ShouldBeNull();

    [Theory]
    [InlineData(123)]
    [InlineData(0)]
    public void Contador_de_basculadas_aceita_inteiros(int tips)
    {
        var reading = Reading.Create(TestData.NewSensor(SensorModel.RainGauge), SensorReadingType.RainTips, tips, TestData.Now);

        reading.IsSuccess.ShouldBeTrue();
        reading.Value.Value.ShouldBe(tips);
    }

    [Fact]
    public void Contador_formatado_com_casas_decimais_zeradas_e_aceito() =>
        Reading.Create(TestData.NewSensor(SensorModel.RainGauge), SensorReadingType.RainTips, 42.00m, TestData.Now)
            .Value.Value.ShouldBe(42m);

    [Fact]
    public void Contador_fracionado_e_rejeitado() =>
        Reading.Create(TestData.NewSensor(SensorModel.RainGauge), SensorReadingType.RainTips, 12.5m, TestData.Now)
            .Error.Code.ShouldBe("Reading.NotACounter");

    [Fact]
    public void Contador_negativo_e_rejeitado() =>
        Reading.Create(TestData.NewSensor(SensorModel.RainGauge), SensorReadingType.RainTips, -1m, TestData.Now)
            .Error.Code.ShouldBe("Reading.OutOfRange");

    [Fact]
    public void Pluviometro_so_publica_basculadas() =>
        Reading.Create(TestData.NewSensor(SensorModel.RainGauge), SensorReadingType.Temperature, 20m, TestData.Now)
            .Error.Code.ShouldBe("Reading.TypeNotSupported");

    [Fact]
    public void Basculadas_de_um_BME280_sao_rejeitadas() =>
        Reading.Create(TestData.NewSensor(SensorModel.BME280), SensorReadingType.RainTips, 3m, TestData.Now)
            .Error.Code.ShouldBe("Reading.TypeNotSupported");

    [Fact]
    public void Update_grava_calibracao_do_pluviometro()
    {
        var sensor = TestData.NewSensor(SensorModel.RainGauge, "QUINTAL");

        sensor.Update(sensor.Name, sensor.Location, true, TestData.Now, 0.2794m).IsSuccess.ShouldBeTrue();

        sensor.RainMmPerTip.ShouldBe(0.2794m);
        sensor.EffectiveRainMmPerTip.ShouldBe(0.2794m);
    }

    [Fact]
    public void Update_sem_calibracao_mantem_a_atual()
    {
        var sensor = TestData.NewSensor(SensorModel.RainGauge);
        sensor.Update(sensor.Name, null, true, TestData.Now, 0.5m);

        sensor.Update("PLUVIOMETRO - OUTRO", null, true, TestData.Now);

        sensor.EffectiveRainMmPerTip.ShouldBe(0.5m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.001)]
    [InlineData(11)]
    public void Update_rejeita_calibracao_fora_da_faixa(decimal mm)
    {
        var sensor = TestData.NewSensor(SensorModel.RainGauge);

        sensor.Update(sensor.Name, null, true, TestData.Now, mm).Error.Code.ShouldBe("Sensor.InvalidRainMmPerTip");
        sensor.EffectiveRainMmPerTip.ShouldBe(Sensor.DefaultRainMmPerTip);
    }

    [Fact]
    public void Calibracao_e_ignorada_em_sensor_que_nao_e_pluviometro()
    {
        var sensor = TestData.NewSensor(SensorModel.HDC1080);

        sensor.Update(sensor.Name, null, true, TestData.Now, 0.3m).IsSuccess.ShouldBeTrue();

        sensor.RainMmPerTip.ShouldBeNull();
    }
}
