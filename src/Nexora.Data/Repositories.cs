using System.Text.Json;
using Nexora.Core;
using Nexora.Core.Actions;
using Nexora.Core.Panels;

namespace Nexora.Data;

public sealed class ActionRepository
{
    private readonly NexoraDatabase _db;
    public ActionRepository(NexoraDatabase db) => _db = db;

    /// <summary>Сохраняет только корректные действия: невалидное в библиотеку не попадёт.</summary>
    public void Save(ActionDefinition a)
    {
        var v = ActionValidator.Validate(a);
        if (!v.IsValid)
            throw new InvalidOperationException(string.Join("; ", v.Errors.Select(e => e.Message)));
        a.IsAiDraft = false; // сохранение = пользователь проверил и принял
        var json = JsonSerializer.Serialize(a, NexoraJson.Options);
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c,
            "INSERT INTO actions(id,name,json,updated) VALUES($id,$n,$j,$u) " +
            "ON CONFLICT(id) DO UPDATE SET name=$n, json=$j, updated=$u",
            ("$id", a.Id.ToString()), ("$n", a.Name), ("$j", json), ("$u", NexoraDatabase.Now()));
        cmd.ExecuteNonQuery();
    }

    public List<ActionDefinition> GetAll()
    {
        var list = new List<ActionDefinition>();
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c, "SELECT json FROM actions ORDER BY name COLLATE NOCASE");
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var a = JsonSerializer.Deserialize<ActionDefinition>(r.GetString(0), NexoraJson.Options);
            if (a != null) list.Add(a);
        }
        return list;
    }

    public ActionDefinition? Get(Guid id) => GetAll().FirstOrDefault(a => a.Id == id);

    public void Delete(Guid id)
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c, "DELETE FROM actions WHERE id=$id", ("$id", id.ToString()));
        cmd.ExecuteNonQuery();
    }
}

public sealed class PanelRepository
{
    private readonly NexoraDatabase _db;
    public PanelRepository(NexoraDatabase db) => _db = db;

    public void Save(PanelDefinition p, ISet<Guid> knownActionIds)
    {
        var v = PanelValidator.Validate(p, knownActionIds);
        if (!v.IsValid)
            throw new InvalidOperationException(string.Join("; ", v.Errors.Select(e => e.Message)));
        var json = PanelSerializer.ToJson(p);
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c,
            "INSERT INTO panels(id,name,json,updated) VALUES($id,$n,$j,$u) " +
            "ON CONFLICT(id) DO UPDATE SET name=$n, json=$j, updated=$u",
            ("$id", p.Id.ToString()), ("$n", p.Name), ("$j", json), ("$u", NexoraDatabase.Now()));
        cmd.ExecuteNonQuery();
    }

    public List<PanelDefinition> GetAll()
    {
        var list = new List<PanelDefinition>();
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c, "SELECT json FROM panels ORDER BY name COLLATE NOCASE");
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(PanelSerializer.FromJson(r.GetString(0)));
        return list;
    }

    public void Delete(Guid id)
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c, "DELETE FROM panels WHERE id=$id", ("$id", id.ToString()));
        cmd.ExecuteNonQuery();
    }
}

public sealed class SettingsRepository
{
    private readonly NexoraDatabase _db;
    public SettingsRepository(NexoraDatabase db) => _db = db;

    public string? Get(string key)
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c, "SELECT value FROM settings WHERE key=$k", ("$k", key));
        return cmd.ExecuteScalar() as string;
    }

    public void Set(string key, string value)
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c,
            "INSERT INTO settings(key,value) VALUES($k,$v) ON CONFLICT(key) DO UPDATE SET value=$v",
            ("$k", key), ("$v", value));
        cmd.ExecuteNonQuery();
    }
}

public sealed record HistoryEntry(DateTimeOffset Time, string ActionName, bool Success, string Message);
public sealed record ActionStat(string Name, int Total, int Failures);

public sealed class HistoryRepository
{
    private readonly NexoraDatabase _db;
    public HistoryRepository(NexoraDatabase db) => _db = db;

    public void Add(string actionName, bool success, string message)
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c,
            "INSERT INTO history(ts,action_name,success,message) VALUES($t,$n,$s,$m)",
            ("$t", NexoraDatabase.Now()), ("$n", actionName), ("$s", success ? 1 : 0), ("$m", message));
        cmd.ExecuteNonQuery();
    }

    public int Count()
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c, "SELECT COUNT(*) FROM history");
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public void Clear()
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c, "DELETE FROM history");
        cmd.ExecuteNonQuery();
    }

    /// <summary>Самые часто запускаемые действия (без операций магазина).</summary>
    public List<ActionStat> Top(int count)
    {
        var list = new List<ActionStat>();
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c,
            "SELECT action_name, COUNT(*), SUM(CASE WHEN success=0 THEN 1 ELSE 0 END) FROM history " +
            "WHERE action_name NOT LIKE 'Установка:%' AND action_name NOT LIKE 'Удаление:%' AND action_name NOT LIKE 'Обновление:%' " +
            "GROUP BY action_name ORDER BY COUNT(*) DESC, action_name LIMIT $n", ("$n", count));
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new ActionStat(r.GetString(0), (int)r.GetInt64(1), r.IsDBNull(2) ? 0 : (int)r.GetInt64(2)));
        return list;
    }

    public List<HistoryEntry> Recent(int count)
    {
        var list = new List<HistoryEntry>();
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c,
            "SELECT ts,action_name,success,message FROM history ORDER BY id DESC LIMIT $n", ("$n", count));
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new HistoryEntry(DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(0)),
                r.GetString(1), r.GetInt64(2) == 1, r.GetString(3)));
        return list;
    }
}

public sealed class TrustedDevice
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public byte[] PublicKey { get; set; } = Array.Empty<byte>();
    public DateTimeOffset AddedUtc { get; set; } = DateTimeOffset.UtcNow;
    public bool Revoked { get; set; }
}

public sealed class TrustedDeviceRepository
{
    private readonly NexoraDatabase _db;
    public TrustedDeviceRepository(NexoraDatabase db) => _db = db;

    public void Add(TrustedDevice d)
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c,
            "INSERT INTO trusted_devices(id,name,public_key,added,revoked) VALUES($id,$n,$k,$a,0) " +
            "ON CONFLICT(public_key) DO UPDATE SET revoked=0, name=$n",
            ("$id", d.Id.ToString()), ("$n", d.Name), ("$k", d.PublicKey), ("$a", d.AddedUtc.ToUnixTimeMilliseconds()));
        cmd.ExecuteNonQuery();
    }

    public List<TrustedDevice> GetAll()
    {
        var list = new List<TrustedDevice>();
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c, "SELECT id,name,public_key,added,revoked FROM trusted_devices ORDER BY added");
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new TrustedDevice
            {
                Id = Guid.Parse(r.GetString(0)),
                Name = r.GetString(1),
                PublicKey = (byte[])r[2],
                AddedUtc = DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(3)),
                Revoked = r.GetInt64(4) == 1
            });
        return list;
    }

    public bool IsTrusted(byte[] publicKey)
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c,
            "SELECT COUNT(*) FROM trusted_devices WHERE public_key=$k AND revoked=0", ("$k", publicKey));
        return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
    }

    public void Revoke(Guid id)
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c, "UPDATE trusted_devices SET revoked=1 WHERE id=$id", ("$id", id.ToString()));
        cmd.ExecuteNonQuery();
    }
}

public sealed record AppNotification(long Id, DateTimeOffset Time, string Category, int Priority, string Title, string Body);

public sealed class NotificationRepository
{
    private readonly NexoraDatabase _db;
    public NotificationRepository(NexoraDatabase db) => _db = db;

    public void Add(string category, int priority, string title, string body)
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c,
            "INSERT INTO notifications(ts,category,priority,title,body) VALUES($t,$c,$p,$ti,$b)",
            ("$t", NexoraDatabase.Now()), ("$c", category), ("$p", priority), ("$ti", title), ("$b", body));
        cmd.ExecuteNonQuery();
    }

    public List<AppNotification> Recent(int count)
    {
        var list = new List<AppNotification>();
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c,
            "SELECT id,ts,category,priority,title,body FROM notifications ORDER BY id DESC LIMIT $n", ("$n", count));
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new AppNotification(r.GetInt64(0), DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(1)),
                r.GetString(2), (int)r.GetInt64(3), r.GetString(4), r.GetString(5)));
        return list;
    }

    public void Clear()
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c, "DELETE FROM notifications");
        cmd.ExecuteNonQuery();
    }
}

public sealed record AiHistoryEntry(long Id, DateTimeOffset Time, string Prompt, bool Ok, string? ResultJson, string? Error);

public sealed class AiHistoryRepository
{
    private readonly NexoraDatabase _db;
    public AiHistoryRepository(NexoraDatabase db) => _db = db;

    public void Add(string prompt, bool ok, string? resultJson, string? error)
    {
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c,
            "INSERT INTO ai_history(ts,prompt,ok,result_json,error) VALUES($t,$p,$o,$r,$e)",
            ("$t", NexoraDatabase.Now()), ("$p", prompt), ("$o", ok ? 1 : 0), ("$r", resultJson), ("$e", error));
        cmd.ExecuteNonQuery();
    }

    public List<AiHistoryEntry> Recent(int count)
    {
        var list = new List<AiHistoryEntry>();
        using var c = _db.Open();
        using var cmd = NexoraDatabase.Cmd(c,
            "SELECT id,ts,prompt,ok,result_json,error FROM ai_history ORDER BY id DESC LIMIT $n", ("$n", count));
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new AiHistoryEntry(r.GetInt64(0), DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(1)),
                r.GetString(2), r.GetInt64(3) == 1,
                r.IsDBNull(4) ? null : r.GetString(4), r.IsDBNull(5) ? null : r.GetString(5)));
        return list;
    }
}
