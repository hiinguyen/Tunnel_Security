using BackendV2.Gateway.Ingress;

namespace BackendV2.Tests.Ingress;

public class DuplicateFilterTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 21, 8, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Second_sight_inside_the_window_is_a_duplicate_and_does_not_extend_it()
    {
        var filter = new DuplicateFilter();

        Assert.False(filter.IsDuplicate(1, 5, 10, T0));
        Assert.True(filter.IsDuplicate(1, 5, 10, T0.AddSeconds(30)));
        Assert.True(filter.IsDuplicate(1, 5, 10, T0.AddSeconds(59)));
        Assert.False(filter.IsDuplicate(1, 5, 10, T0.AddSeconds(60)));
    }

    [Fact]
    public void Keys_are_scoped_by_gateway_and_boot()
    {
        var filter = new DuplicateFilter();

        Assert.False(filter.IsDuplicate(1, 5, 10, T0));
        Assert.False(filter.IsDuplicate(2, 5, 10, T0));
        Assert.False(filter.IsDuplicate(1, 6, 10, T0));
    }

    [Fact]
    public void New_boot_forgets_the_old_keys_of_that_gateway_only()
    {
        var filter = new DuplicateFilter();
        filter.IsDuplicate(1, 5, 10, T0);
        filter.IsDuplicate(2, 5, 10, T0);

        Assert.False(filter.IsDuplicate(1, 6, 1, T0.AddSeconds(1)));  // boot mới của gw 1.
        Assert.False(filter.IsDuplicate(1, 5, 10, T0.AddSeconds(2))); // bộ nhớ boot cũ đã bị xoá.
        Assert.True(filter.IsDuplicate(2, 5, 10, T0.AddSeconds(2)));  // gw 2 không bị ảnh hưởng.
    }

    [Fact]
    public void Memory_does_not_grow_without_bound()
    {
        var filter = new DuplicateFilter();

        for (var i = 0; i < 1000; i++)
        {
            filter.IsDuplicate(1, 1, i, T0.AddSeconds(i));
        }

        Assert.InRange(filter.RememberedKeys, 1, 61);
    }
}
