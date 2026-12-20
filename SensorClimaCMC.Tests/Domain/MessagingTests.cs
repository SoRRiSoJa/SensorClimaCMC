using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Domain.Messaging;
using SensorClimaCMC.Tests.Fakers;

namespace SensorClimaCMC.Tests.Domain;

public class MessagingTests
{
    private static readonly RetryPolicy Policy = new(3, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5));

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(3, 5)] // teto
    [InlineData(30, 5)]
    public void Backoff_exponencial_com_teto(int attempt, int expectedSeconds) =>
        Policy.DelayFor(attempt).ShouldBe(TimeSpan.FromSeconds(expectedSeconds));

    [Fact]
    public void Inbox_vai_para_DeadLetter_apos_maximo_de_tentativas()
    {
        var message = InboxMessage.Create("id-1", "q", "sensors.readings.1", "{}", TestData.Now);

        message.ScheduleRetry("falha 1", TestData.Now, Policy);
        message.Status.ShouldBe(InboxMessageStatus.Pending);
        message.NextAttemptAt.ShouldBe(TestData.Now.AddSeconds(2));

        message.ScheduleRetry("falha 2", TestData.Now, Policy);
        message.ScheduleRetry("falha 3", TestData.Now, Policy);

        message.Status.ShouldBe(InboxMessageStatus.DeadLetter);
        message.Attempts.ShouldBe(3);
        message.LastError.ShouldBe("falha 3");
    }

    [Fact]
    public void Requeue_so_vale_para_mensagens_com_falha()
    {
        var message = InboxMessage.Create("id-2", "q", "t", "{}", TestData.Now);
        message.Requeue(TestData.Now).ShouldBeFalse();

        message.MarkFailed("payload inválido", TestData.Now);
        message.Requeue(TestData.Now.AddMinutes(1)).ShouldBeTrue();

        message.Status.ShouldBe(InboxMessageStatus.Pending);
        message.Attempts.ShouldBe(0);
        message.ProcessedAt.ShouldBeNull();
    }

    [Fact]
    public void Erro_muito_longo_e_truncado()
    {
        var message = InboxMessage.Create("id-3", "q", "t", "{}", TestData.Now);
        message.MarkFailed(new string('e', 10_000), TestData.Now);
        message.LastError!.Length.ShouldBe(InboxMessage.MaxErrorLength);
    }
}
