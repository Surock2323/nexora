using Microsoft.Data.Sqlite;
using Nexora.Core.Actions;
using Nexora.Core.Panels;
using Nexora.Data;
using Xunit;

namespace Nexora.Tests;

public sealed class DataTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "nexora-test-" + Guid.NewGuid() + ".db");
    private readonly NexoraDatabase _db;

    public DataTests() => _db = new NexoraDatabase(_path);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _path, _path + "-wal", _path + "-shm" })
        {
            try { if (File.Exists(f)) File.Delete(f); } catch { /* временный файл, не критично */ }
        }
    }

    private static ActionDefinition ValidAction(string name = "Музыка")
    {
        var a = new ActionDefinition { Name = name };
        var s = new ActionStep { Operation = OperationType.OpenUrl };
        s.Parameters["url"] = "https://music.youtube.com";
        a.Steps.Add(s);
        return a;
    }

    [Fact]
    public void Action_SaveGetDelete()
    {
        var repo = new ActionRepository(_db);
        var a = ValidAction();
        a.IsAiDraft = true;
        repo.Save(a);

        var back = repo.Get(a.Id);
        Assert.NotNull(back);
        Assert.Equal("Музыка", back!.Name);
        Assert.False(back.IsAiDraft); // после сохранения это уже не черновик
        Assert.Single(back.Steps);

        repo.Delete(a.Id);
        Assert.Null(repo.Get(a.Id));
    }

    [Fact]
    public void Action_Save_Upserts()
    {
        var repo = new ActionRepository(_db);
        var a = ValidAction();
        repo.Save(a);
        a.Name = "Новое имя";
        repo.Save(a);
        Assert.Single(repo.GetAll());
        Assert.Equal("Новое имя", repo.GetAll()[0].Name);
    }

    [Fact]
    public void Action_Invalid_IsNotSaved()
    {
        var repo = new ActionRepository(_db);
        var bad = new ActionDefinition { Name = "" };
        Assert.Throws<InvalidOperationException>(() => repo.Save(bad));
        Assert.Empty(repo.GetAll());
    }

    [Fact]
    public void Panel_SaveRequiresKnownActions()
    {
        var actions = new ActionRepository(_db);
        var panels = new PanelRepository(_db);
        var a = ValidAction();
        actions.Save(a);

        var p = new PanelDefinition { Name = "Работа", Layout = GridLayout.Grid3x2 };
        p.Pages[0].Cells.Add(new PanelCell { Index = 0, ActionId = Guid.NewGuid() });
        Assert.Throws<InvalidOperationException>(() => panels.Save(p, new HashSet<Guid> { a.Id }));

        p.Pages[0].Cells[0].ActionId = a.Id;
        panels.Save(p, new HashSet<Guid> { a.Id });
        Assert.Single(panels.GetAll());
    }

    [Fact]
    public void Settings_RoundTrip()
    {
        var s = new SettingsRepository(_db);
        Assert.Null(s.Get("theme"));
        s.Set("theme", "light");
        s.Set("theme", "dark");
        Assert.Equal("dark", s.Get("theme"));
    }

    [Fact]
    public void History_ReturnsNewestFirst()
    {
        var h = new HistoryRepository(_db);
        h.Add("A", true, "");
        h.Add("B", false, "ошибка");
        var list = h.Recent(10);
        Assert.Equal("B", list[0].ActionName);
        Assert.False(list[0].Success);
        Assert.Equal("A", list[1].ActionName);
    }

    [Fact]
    public void TrustedDevice_RevokeRemovesTrust()
    {
        var repo = new TrustedDeviceRepository(_db);
        var key = new byte[] { 1, 2, 3, 4 };
        var d = new TrustedDevice { Name = "Pixel", PublicKey = key };
        repo.Add(d);

        Assert.True(repo.IsTrusted(key));
        Assert.False(repo.IsTrusted(new byte[] { 9, 9 }));

        repo.Revoke(d.Id);
        Assert.False(repo.IsTrusted(key));
        Assert.True(repo.GetAll()[0].Revoked);
    }
}

public sealed class DataTests2 : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "nexora-test2-" + Guid.NewGuid() + ".db");
    private readonly NexoraDatabase _db;
    public DataTests2() => _db = new NexoraDatabase(_path);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _path, _path + "-wal", _path + "-shm" })
        {
            try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
    }

    [Fact]
    public void Notifications_AddRecentClear()
    {
        var r = new NotificationRepository(_db);
        r.Add("disk", 2, "Мало места", "Диск C: меньше 10 ГБ");
        r.Add("action", 1, "Готово", "Действие выполнено");
        var list = r.Recent(10);
        Assert.Equal(2, list.Count);
        Assert.Equal("Готово", list[0].Title);
        r.Clear();
        Assert.Empty(r.Recent(10));
    }

    [Fact]
    public void AiHistory_StoresSuccessAndError()
    {
        var r = new AiHistoryRepository(_db);
        r.Add("открой steam", true, "{}", null);
        r.Add("плохо", false, null, "Неверный ключ");
        var list = r.Recent(10);
        Assert.Equal("плохо", list[0].Prompt);
        Assert.False(list[0].Ok);
        Assert.Equal("Неверный ключ", list[0].Error);
        Assert.Null(list[0].ResultJson);
        Assert.True(list[1].Ok);
    }

    [Fact]
    public void TrustedDevice_ReAddAfterRevoke_Reactivates()
    {
        var repo = new TrustedDeviceRepository(_db);
        var key = new byte[] { 5, 6, 7 };
        var d = new TrustedDevice { Name = "Pixel", PublicKey = key };
        repo.Add(d);
        repo.Revoke(d.Id);
        Assert.False(repo.IsTrusted(key));
        repo.Add(new TrustedDevice { Name = "Pixel 2", PublicKey = key });
        Assert.True(repo.IsTrusted(key));
        Assert.Single(repo.GetAll());
    }
}

public sealed class DataTests3 : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), "nexora-test3-" + Guid.NewGuid() + ".db");
    private readonly NexoraDatabase _db;
    public DataTests3() => _db = new NexoraDatabase(_path);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var f in new[] { _path, _path + "-wal", _path + "-shm" })
        {
            try { if (File.Exists(f)) File.Delete(f); } catch { }
        }
    }

    [Fact]
    public void History_TopCountsAndFailures_IgnoreStoreEntries()
    {
        var h = new HistoryRepository(_db);
        h.Add("Музыка", true, "");
        h.Add("Музыка", false, "ошибка");
        h.Add("Музыка", true, "");
        h.Add("Игра", true, "");
        h.Add("Установка: Steam", true, "");
        var top = h.Top(10);
        Assert.Equal(2, top.Count);
        Assert.Equal("Музыка", top[0].Name);
        Assert.Equal(3, top[0].Total);
        Assert.Equal(1, top[0].Failures);
        Assert.Equal(5, h.Count());
        h.Clear();
        Assert.Equal(0, h.Count());
    }
}
