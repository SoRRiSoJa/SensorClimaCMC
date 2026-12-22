using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Domain.Services;

namespace SensorClimaCMC.Tests.Domain;

public class PsychrometricsTests
{
    [Theory]
    [InlineData(25, 60, 16.7)]   // tabela psicrométrica
    [InlineData(20, 100, 20.0)]  // saturado: orvalho = temperatura
    [InlineData(30, 30, 10.5)]
    public void Ponto_de_orvalho_pela_formula_de_Magnus(double t, double rh, double expected) =>
        Psychrometrics.DewPoint(t, rh)!.Value.ShouldBe(expected, 0.15);

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Umidade_invalida_nao_gera_ponto_de_orvalho(double rh) =>
        Psychrometrics.DewPoint(25, rh).ShouldBeNull();

    [Theory]
    [InlineData(32.2, 70, 41.1)]  // NOAA: 90 °F / 70 % → 106 °F
    [InlineData(26.7, 40, 26.9)]  // 80 °F / 40 % → 80 °F
    [InlineData(37.8, 10, 34.5)]  // ajuste de umidade baixa: 100 °F / 10 % → Rothfusz 94,75 − 0,63 = 94,1 °F
    public void Indice_de_calor_do_NOAA(double t, double rh, double expected) =>
        Psychrometrics.HeatIndex(t, rh)!.Value.ShouldBe(expected, 0.6);

    [Fact]
    public void Abaixo_de_27_graus_o_indice_de_calor_fica_perto_da_temperatura() =>
        Psychrometrics.HeatIndex(20, 50)!.Value.ShouldBe(19.4, 1.0);

    [Fact]
    public void Umidade_absoluta_em_gramas_por_metro_cubico() =>
        Psychrometrics.AbsoluteHumidity(25, 50)!.Value.ShouldBe(11.5, 0.2);

    [Fact]
    public void Reduz_pressao_da_estacao_ao_nivel_do_mar() =>
        Psychrometrics.SeaLevelPressure(925.0, 20, 760)!.Value.ShouldBe(1009.9, 0.1); // fórmula hipsométrica (Bosch)

    [Fact]
    public void Pressao_que_ja_esta_ao_nivel_do_mar_nao_e_reduzida_de_novo() =>
        Psychrometrics.SeaLevelPressure(1014, 21, 758).ShouldBeNull(); // daria ~1106 hPa: impossível
}

public class SensorFusionTests
{
    private static FusionInput In(SensorModel model, decimal value) => new(Guid.NewGuid(), $"{model} - X", model, value);

    [Fact]
    public void Media_ponderada_pelo_inverso_da_variancia_do_datasheet()
    {
        // BME280 σ 0,5 → peso 4; HDC1080 σ 0,2 → peso 25
        var result = SensorFusion.Combine(SensorReadingType.Temperature, [In(SensorModel.BME280, 20m), In(SensorModel.HDC1080, 21m)])!;

        result.Value.ShouldBe(20.8621m, 0.0001m);
        result.Contributions[0].Weight.ShouldBe(4.0 / 29, 1e-6);
        result.Contributions[1].Weight.ShouldBe(25.0 / 29, 1e-6);
        result.Spread.ShouldBe(1m);
        result.Uncertainty.ShouldBe(0.1857m); // √(1/29)
    }

    [Fact]
    public void Com_tres_ou_mais_sensores_descarta_o_discrepante()
    {
        var result = SensorFusion.Combine(SensorReadingType.Temperature,
            [In(SensorModel.BME280, 20m), In(SensorModel.HDC1080, 21m), In(SensorModel.HDC1080, 35m)])!;

        result.Contributions[2].Excluded.ShouldBeTrue();
        result.Contributions[2].Weight.ShouldBe(0);
        result.Value.ShouldBe(20.8621m, 0.0001m);
        result.Spread.ShouldBe(1m);
    }

    [Fact]
    public void Com_dois_sensores_nao_ha_como_saber_qual_esta_errado_e_nada_e_descartado()
    {
        var result = SensorFusion.Combine(SensorReadingType.Humidity, [In(SensorModel.BME280, 40m), In(SensorModel.HDC1080, 80m)])!;
        result.Contributions.ShouldAllBe(c => !c.Excluded);
    }

    [Fact]
    public void Sensores_concordando_dentro_da_exatidao_nao_sao_descartados()
    {
        // MAD = 0 → o limite cai para 3σ do sensor (0,6 °C no HDC1080)
        var result = SensorFusion.Combine(SensorReadingType.Temperature,
            [In(SensorModel.HDC1080, 21m), In(SensorModel.HDC1080, 21m), In(SensorModel.HDC1080, 21.5m)])!;
        result.Contributions.ShouldAllBe(c => !c.Excluded);
    }

    [Fact]
    public void Um_sensor_so_vale_ele_mesmo_e_nenhum_e_nulo()
    {
        SensorFusion.Combine(SensorReadingType.Pressure, [In(SensorModel.BME280, 1013.2m)])!.Value.ShouldBe(1013.2m);
        SensorFusion.Combine(SensorReadingType.Pressure, []).ShouldBeNull();
    }
}
