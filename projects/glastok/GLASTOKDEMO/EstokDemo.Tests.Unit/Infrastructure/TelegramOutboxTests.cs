using EstokDemo.Application.Services;
using EstokDemo.Core.Entities;
using EstokDemo.Core.Interfaces;
using EstokDemo.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace EstokDemo.Tests.Unit.Infrastructure;

public sealed class TelegramOutboxTests
{
    [Fact]
    public void Constructor_DoesNotCallTelegramHttp()
    {
        var handler = new CountingHandler();
        var service = CreateService(handler, out _, out _);
        Assert.NotNull(service);
        Assert.Equal(0, handler.Calls);
        Assert.DoesNotContain("GetAwaiter().GetResult()", File.ReadAllText(FindTelegramServicePath()));
    }

    [Fact]
    public async Task RoleNotifications_EnqueueInsteadOfDirectSend()
    {
        var handler = new CountingHandler();
        var service = CreateService(handler, out var users, out var outbox);
        users.Setup(x => x.GetTelegramChatIdsByRolesAsync(
                It.IsAny<IReadOnlyList<string>?>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { "111", "222" });

        await service.SendNotificationToRolesAsync(new[] { "Admin" }, "stok uyarısı");

        outbox.Verify(
            x => x.EnqueueAsync(
                It.Is<IEnumerable<(string ChatId, string Message)>>(rows =>
                    rows.Count() == 2 && rows.All(r => r.Message == "stok uyarısı")),
                It.IsAny<CancellationToken>()),
            Times.Once);
        Assert.Equal(0, handler.Calls);
    }

    [Fact]
    public async Task SendMessageAsync_PostsDirectlyToTelegram()
    {
        var handler = new CountingHandler { StatusCode = System.Net.HttpStatusCode.OK };
        var service = CreateService(handler, out _, out _);
        var sent = await service.SendMessageAsync("999", "test");
        Assert.True(sent);
        Assert.Equal(1, handler.SendCalls);
    }

    [Fact]
    public async Task Worker_UpdatesSequentiallyAfterParallelSends()
    {
        var pending = new List<TelegramOutbox>
        {
            new() { Id = 1, ChatId = "a", Message = "m1", Status = TelegramOutboxStatus.Sending },
            new() { Id = 2, ChatId = "b", Message = "m2", Status = TelegramOutboxStatus.Sending }
        };
        var updateOrder = new List<long>();
        var sendStarted = 0;
        var updatesDuringSend = 0;

        var outbox = new Mock<ITelegramOutboxRepository>();
        outbox.Setup(x => x.DequeuePendingAsync(It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(pending);
        outbox.Setup(x => x.UpdateAsync(It.IsAny<TelegramOutbox>(), It.IsAny<CancellationToken>()))
            .Returns<TelegramOutbox, CancellationToken>((item, _) =>
            {
                if (Volatile.Read(ref sendStarted) > 0 && Volatile.Read(ref sendStarted) < pending.Count)
                    Interlocked.Increment(ref updatesDuringSend);
                updateOrder.Add(item.Id);
                return Task.CompletedTask;
            });
        outbox.Setup(x => x.CountPendingAsync(It.IsAny<CancellationToken>())).ReturnsAsync(0);

        var telegram = new Mock<ITelegramService>();
        telegram.Setup(x => x.SendMessageAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (string _, string _, CancellationToken ct) =>
            {
                Interlocked.Increment(ref sendStarted);
                await Task.Delay(30, ct);
                Interlocked.Decrement(ref sendStarted);
                return true;
            });

        var provider = new Mock<IServiceProvider>();
        provider.Setup(x => x.GetService(typeof(ITelegramOutboxRepository))).Returns(outbox.Object);
        provider.Setup(x => x.GetService(typeof(ITelegramService))).Returns(telegram.Object);
        var scope = new Mock<IServiceScope>();
        scope.Setup(x => x.ServiceProvider).Returns(provider.Object);
        var factory = new Mock<IServiceScopeFactory>();
        factory.Setup(x => x.CreateScope()).Returns(scope.Object);

        var worker = new TelegramOutboxWorker(factory.Object, NullLogger<TelegramOutboxWorker>.Instance);
        await worker.ProcessBatchAsync(CancellationToken.None);

        Assert.Equal(new long[] { 1, 2 }, updateOrder);
        Assert.Equal(0, updatesDuringSend);
        Assert.Contains("foreach (var (item, sent) in outcomes)", File.ReadAllText(FindWorkerPath()));
        Assert.Contains("await Parallel.ForEachAsync", File.ReadAllText(FindWorkerPath()));
    }

    private static TelegramService CreateService(
        CountingHandler handler,
        out Mock<IUserRepository> users,
        out Mock<ITelegramOutboxRepository> outbox)
    {
        users = new Mock<IUserRepository>();
        outbox = new Mock<ITelegramOutboxRepository>();
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Telegram:BotToken"] = "123:test-token"
            })
            .Build();
        return new TelegramService(
            config,
            new HttpClient(handler),
            users.Object,
            outbox.Object,
            NullLogger<TelegramService>.Instance);
    }

    private static string FindTelegramServicePath()
        => Path.Combine(FindProjectRoot(), "EstokDemo.Infrastructure", "Services", "TelegramService.cs");

    private static string FindWorkerPath()
        => Path.Combine(FindProjectRoot(), "EstokDemo.Infrastructure", "Services", "TelegramOutboxWorker.cs");

    private static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "EstokDemo.Infrastructure")))
                return directory.FullName;
            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Project root not found.");
    }

    private sealed class CountingHandler : HttpMessageHandler
    {
        public int Calls;
        public int SendCalls;
        public System.Net.HttpStatusCode StatusCode = System.Net.HttpStatusCode.OK;

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Calls);
            if (request.Method == HttpMethod.Post)
                Interlocked.Increment(ref SendCalls);
            return Task.FromResult(new HttpResponseMessage(StatusCode)
            {
                Content = new StringContent("{\"ok\":true}")
            });
        }
    }
}
