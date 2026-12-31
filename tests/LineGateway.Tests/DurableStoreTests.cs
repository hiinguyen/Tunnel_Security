using LineGateway.MqttPart;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace LineGateway.Tests;

public class DurableStoreTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("durable-store-");
    private readonly FakeTimeProvider _time = new(TestClock.Start);

    private string StorePath => Path.Combine(_dir.FullName, "sub", "mqtt-state.json");

    private DurableStore Open() => new(StorePath, NullLogger<DurableStore>.Instance);

    public void Dispose() => _dir.Delete(recursive: true);

    [Fact]
    public void Boot_increases_by_one_across_instances_on_the_same_file()
    {
        var first = Open().StartNewBoot(_time);
        var second = Open().StartNewBoot(_time);
        var third = Open().StartNewBoot(_time);

        Assert.Equal(first + 1, second);
        Assert.Equal(second + 1, third);
        Assert.Equal(third, Open().Boot);
    }

    [Fact]
    public void Missing_file_gives_a_fresh_boot_from_the_clock_and_writes_it_to_disk_before_returning()
    {
        var store = Open();
        Assert.Equal(0, store.Boot);
        Assert.False(File.Exists(StorePath));

        var boot = store.StartNewBoot(_time);

        Assert.Equal(TestClock.Start.ToUnixTimeSeconds(), boot);
        Assert.True(File.Exists(StorePath));   // Phụ lục A Mục 4: boot phải xuống đĩa trước bản tin đầu
        Assert.Equal(boot, Open().Boot);
    }

    [Fact]
    public void Corrupt_file_starts_a_boot_larger_than_any_previous_small_counter_and_is_rewritten_valid()
    {
        // Bộ đếm nhỏ do các lần khởi động trước để lại (tệp có sẵn, không phải số lấy từ đồng hồ).
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        File.WriteAllText(StorePath, "{\"boot\":41,\"commands\":[]}");
        var store = Open();
        var previous = store.StartNewBoot(_time);
        Assert.Equal(42, previous);
        File.WriteAllText(StorePath, "{ this is not json");

        var recovered = Open().StartNewBoot(_time);

        Assert.True(recovered > previous, $"{recovered} must exceed {previous}");
        Assert.Equal(TestClock.Start.ToUnixTimeSeconds(), recovered);
        Assert.Equal(recovered, Open().Boot);   // tệp đã được ghi lại hợp lệ
        Assert.Equal(recovered + 1, Open().StartNewBoot(_time));
    }

    [Fact]
    public void Empty_file_is_treated_like_a_corrupt_one()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        File.WriteAllText(StorePath, "");

        var boot = Open().StartNewBoot(_time);

        Assert.Equal(TestClock.Start.ToUnixTimeSeconds(), boot);
    }

    [Fact]
    public void Half_written_temp_file_does_not_hide_the_last_good_state()
    {
        var store = Open();
        store.StartNewBoot(_time);
        var good = store.StartNewBoot(_time);

        // Mất điện giữa chừng: tệp tạm hỏng nằm cạnh bản cũ còn nguyên (ghi tạm rồi đổi tên).
        File.WriteAllText(StorePath + ".tmp", "{\"boot\":99999,\"comm");

        Assert.Equal(good, Open().Boot);
        Assert.Equal(good + 1, Open().StartNewBoot(_time));
    }

    [Fact]
    public void Commands_round_trip_through_the_file()
    {
        var id = Guid.NewGuid();
        var until = TestClock.Start.AddSeconds(30);
        var remember = TestClock.Start.AddSeconds(120);
        var stored = new StoredCommand(id, "DONE", 1, 0, null, until, remember);
        var second = new StoredCommand(Guid.NewGuid(), null, 0, null, "NO_PATH", until, remember);

        var store = Open();
        store.StartNewBoot(_time);
        store.SaveCommands([stored, second]);

        var reopened = Open();
        Assert.Equal([stored, second], reopened.Commands);
        Assert.Equal(store.Boot, reopened.Boot);   // lưu lệnh không làm mất boot
    }

    [Fact]
    public void Starting_a_new_boot_keeps_the_stored_commands()
    {
        var command = new StoredCommand(Guid.NewGuid(), "SENT", 1, null, null, TestClock.Start.AddSeconds(30), TestClock.Start.AddSeconds(120));
        var store = Open();
        store.StartNewBoot(_time);
        store.SaveCommands([command]);

        var reopened = Open();
        reopened.StartNewBoot(_time);

        Assert.Equal([command], Open().Commands);
    }

    [Fact]
    public void File_without_a_commands_key_still_yields_an_empty_command_list()
    {
        // Tệp sửa tay hoặc từ bản cũ chỉ có boot; CommandTracker.Restore duyệt Commands nên không được là null.
        Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
        File.WriteAllText(StorePath, "{\"boot\":7}");

        var store = Open();

        Assert.Equal(7, store.Boot);
        Assert.NotNull(store.Commands);
        Assert.Empty(store.Commands);
    }
}
