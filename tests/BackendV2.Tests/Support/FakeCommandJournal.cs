using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using BackendV2.Gateway.Commands;

namespace BackendV2.Tests.Support;

internal sealed class FakeCommandJournal : ICommandJournal
{
    private readonly ConcurrentDictionary<Guid, CommandSnapshot> _stored = new();

    public Exception? FailWith { get; set; }

    /// <summary>Gọi ngay khi lệnh được lưu, để test kiểm thứ tự lưu trước, đăng sau.</summary>
    public Action? OnCreate { get; set; }

    public Task CreateAsync(CommandSnapshot command, JsonObject? args, CancellationToken ct)
    {
        if (FailWith is { } failure)
        {
            throw failure;
        }

        OnCreate?.Invoke();
        _stored[command.Id] = command;
        return Task.CompletedTask;
    }

    public void Update(CommandSnapshot command)
    {
        if (_stored.ContainsKey(command.Id))
        {
            _stored[command.Id] = command;
        }
    }

    public Task<CommandSnapshot?> FindAsync(Guid id, CancellationToken ct) => Task.FromResult(_stored.GetValueOrDefault(id));
}
