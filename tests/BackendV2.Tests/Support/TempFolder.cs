namespace BackendV2.Tests.Support;

/// <summary>Thư mục tạm riêng của một test, xóa khi xong.</summary>
internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory("backendv2-tests-").FullName;

    /// <summary>Chuỗi kết nối Sqlite; tắt pooling để tệp được nhả ngay và xóa được.</summary>
    public string Sqlite(string file) => $"Data Source={System.IO.Path.Combine(Path, file)};Pooling=False";

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
