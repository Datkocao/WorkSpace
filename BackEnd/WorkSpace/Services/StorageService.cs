namespace WorkSpace.Services;

public interface IFileStorage
{
    Task SaveAsync(string key, Stream content, CancellationToken ct);

    Stream? OpenRead(string key);

    void Delete(string key);
}

/// <summary>Lưu tệp vào thư mục uploads/ (chỉ dùng khi chạy cục bộ, chưa có kho đối tượng).</summary>
public class LocalFileStorage(IWebHostEnvironment environment) : IFileStorage
{
    private readonly string _root = Path.Combine(environment.ContentRootPath, "uploads");

    public async Task SaveAsync(string key, Stream content, CancellationToken ct)
    {
        Directory.CreateDirectory(_root);
        await using var target = new FileStream(Path.Combine(_root, key), FileMode.CreateNew);
        await content.CopyToAsync(target, ct);
    }

    public Stream? OpenRead(string key)
    {
        var path = Path.Combine(_root, key);
        return File.Exists(path) ? File.OpenRead(path) : null;
    }

    public void Delete(string key) => File.Delete(Path.Combine(_root, key));
}
