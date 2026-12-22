namespace SensorClimaCMC.Domain.Common;

/// <summary>Catálogo de erros de domínio.</summary>
public static class DomainErrors
{
    public static class Sensor
    {
        public static readonly Error NameRequired = Error.Validation("Sensor.NameRequired", "O nome do sensor é obrigatório.");
        public static Error NameTooLong(int max) => Error.Validation("Sensor.NameTooLong", $"O nome do sensor deve ter no máximo {max} caracteres.");
        public static Error NotFound(Guid id) => Error.NotFound("Sensor.NotFound", $"Sensor '{id}' não encontrado.");
        public static Error DuplicateName(string name) => Error.Conflict("Sensor.DuplicateName", $"Já existe um sensor com o nome '{name}'.");
        public static Error InvalidRainMmPerTip(decimal min, decimal max) =>
            Error.Validation("Sensor.InvalidRainMmPerTip", $"A calibração do pluviômetro deve ficar entre {min} e {max} mm por basculada.");
        public static Error NotRainGauge(Guid id) => Error.Validation("Sensor.NotRainGauge", $"O sensor '{id}' não é um pluviômetro.");
    }

    public static class Reading
    {
        public static Error UnknownType(int type) => Error.Validation("Reading.UnknownType", $"Tipo de leitura desconhecido: {type}.");
        public static Error TypeNotSupported(string type, string model) =>
            Error.Validation("Reading.TypeNotSupported", $"O sensor {model} não publica leituras do tipo {type}.");
        public static Error OutOfRange(string type, decimal value, decimal min, decimal max) =>
            Error.Validation("Reading.OutOfRange", $"Valor {value} fora da faixa física de {type} ({min} a {max}).");
        public static Error NotACounter(string type, decimal value) =>
            Error.Validation("Reading.NotACounter", $"{type} é um contador e só aceita inteiros (recebido {value}).");
        public static readonly Error InvalidValue = Error.Validation("Reading.InvalidValue", "Valor da leitura inválido (NaN/Infinito ou não numérico).");
    }

    public static class Weather
    {
        public static readonly Error ForecastUnavailable =
            Error.Unavailable("Weather.ForecastUnavailable", "A previsão do tempo (Open-Meteo) está indisponível no momento.");
        public static readonly Error SatelliteUnavailable =
            Error.Unavailable("Weather.SatelliteUnavailable", "As imagens de satélite (NASA GIBS) estão indisponíveis no momento.");
        public static Error QuantityNotSupported(string quantity) =>
            Error.Validation("Weather.QuantityNotSupported", $"Grandeza '{quantity}' não suportada.");
    }

    public static class Message
    {
        public static readonly Error EmptyPayload = Error.Validation("Message.EmptyPayload", "Payload vazio.");
        public static Error InvalidJson(string detail) => Error.Validation("Message.InvalidJson", $"Payload não é um JSON válido: {detail}");
        public static Error MissingField(string field) => Error.Validation("Message.MissingField", $"Campo obrigatório ausente no payload: {field}.");
        public static Error TopicTypeMismatch(int topicType, int payloadType) =>
            Error.Validation("Message.TopicTypeMismatch", $"Tipo do tópico ({topicType}) difere do tipo do payload ({payloadType}).");
        public static Error NotFound(Guid id) => Error.NotFound("Message.NotFound", $"Mensagem '{id}' não encontrada.");
        public static Error NotRetryable(Guid id) => Error.Conflict("Message.NotRetryable", $"Mensagem '{id}' não está em estado de falha.");
    }
}
