using MediatR;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using SensorClimaCMC.Application.Abstractions.Persistence;
using SensorClimaCMC.Application.Ingestion;
using SensorClimaCMC.Application.Options;
using SensorClimaCMC.Contracts.Realtime;
using SensorClimaCMC.Domain.Common;
using SensorClimaCMC.Domain.Enums;
using SensorClimaCMC.Domain.Messaging;
using SensorClimaCMC.Tests.Fakers;

namespace SensorClimaCMC.Tests.Application;

public class InboxProcessorTests
{
    private readonly IUnitOfWork _uow = Substitute.For<IUnitOfWork>();
    private readonly IInboxRepository _inbox = Substitute.For<IInboxRepository>();
    private readonly ISender _sender = Substitute.For<ISender>();
    private readonly InboxMessage _message = InboxMessage.Create("m-1", "q", "sensors.readings.1", "{}", TestData.Now);
    private readonly InboxProcessor _processor;

    public InboxProcessorTests()
    {
        _processor = new InboxProcessor(_uow, _inbox, _sender, new FakeTimeProvider(new DateTimeOffset(TestData.Now)),
            Microsoft.Extensions.Options.Options.Create(new MessagingOptions { MaxAttempts = 3 }), NullLogger<InboxProcessor>.Instance);
        _inbox.ClaimNextPendingAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns(_message);
        _inbox.GetByIdAsync(_message.Id, Arg.Any<CancellationToken>()).Returns(_message);
        _uow.HasActiveTransaction.Returns(true);
    }

    private static ReadingRegisteredEvent Event() =>
        new(Guid.NewGuid(), Guid.NewGuid(), "BME280 - X", "BME280", "X", 1, "°C", 21m, TestData.Now);

    [Fact]
    public async Task Sem_mensagens_retorna_false()
    {
        _inbox.ClaimNextPendingAsync(Arg.Any<DateTime>(), Arg.Any<CancellationToken>()).Returns((InboxMessage?)null);

        (await _processor.ProcessNextAsync(TestContext.Current.CancellationToken)).ShouldBeFalse();
        await _uow.Received(1).CommitAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Sucesso_marca_processada_na_mesma_transacao()
    {
        _sender.Send(Arg.Any<ProcessSensorMessageCommand>(), Arg.Any<CancellationToken>()).Returns(Result.Success(Event()));

        (await _processor.ProcessNextAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();

        _message.Status.ShouldBe(InboxMessageStatus.Processed);
        await _uow.Received(1).BeginTransactionAsync(Arg.Any<CancellationToken>());
        await _uow.Received(1).CommitAsync(Arg.Any<CancellationToken>());
        await _uow.DidNotReceive().RollbackAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Falha_de_negocio_desfaz_e_marca_Failed_sem_retry()
    {
        _sender.Send(Arg.Any<ProcessSensorMessageCommand>(), Arg.Any<CancellationToken>())
            .Returns(Result.Failure<ReadingRegisteredEvent>(Error.Validation("Message.InvalidJson", "inválido")));

        await _processor.ProcessNextAsync(TestContext.Current.CancellationToken);

        _message.Status.ShouldBe(InboxMessageStatus.Failed);
        _message.LastError!.ShouldContain("Message.InvalidJson");
        await _uow.Received(1).RollbackAsync(Arg.Any<CancellationToken>());
        await _inbox.Received(1).UpdateAsync(_message, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Excecao_transitoria_agenda_nova_tentativa()
    {
        _sender.Send(Arg.Any<ProcessSensorMessageCommand>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new TimeoutException("banco lento"));

        await _processor.ProcessNextAsync(TestContext.Current.CancellationToken);

        _message.Status.ShouldBe(InboxMessageStatus.Pending);
        _message.Attempts.ShouldBe(1);
        _message.NextAttemptAt.ShouldBeGreaterThan(TestData.Now);
        _message.LastError.ShouldBe("banco lento");
    }
}
