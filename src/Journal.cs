using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

public class JournalEntry
{
    public string OperationId { get; set; } = Guid.NewGuid().ToString("D");
    public string BatchId { get; set; } = "";
    public int Sequence { get; set; }
    public string TimestampUtc { get; set; } = DateTime.UtcNow.ToString("O");
    public string MachineId { get; set; } = "";
    public string UserSid { get; set; } = "";
    public string Scope { get; set; } = "User"; // User or Machine
    public string TargetId { get; set; } = "";
    public string ActionType { get; set; } = "";
    public string Label { get; set; } = "";
    public string PreStateType { get; set; } = "String";
    public string PreState { get; set; } = "";
    public string PostStateExpected { get; set; } = "";
    public string PostStateObserved { get; set; } = "";
    public string CatalogVersion { get; set; } = Rules.CatalogVersion;
    public string Status { get; set; } = "Pendente"; // Pendente, Aplicado, Já estava assim, Ignorado, Recusado, Falhou, Aguardando verificação, Restaurado, Conflito externo, Irreversível
    public bool Irreversible { get; set; }
    public string DependsOnOperationId { get; set; } = "";

    // Backwards-compatible aliases used in UI
    public string Key { get => TargetId; set => TargetId = value; }
    public string Before { get => PreState; set => PreState = value; }
    public string After { get => PostStateExpected; set => PostStateExpected = value; }
    public string When
    {
        get
        {
            if (DateTime.TryParse(TimestampUtc, null, System.Globalization.DateTimeStyles.RoundtripKind, out var dt))
                return dt.ToLocalTime().ToString("dd/MM/yyyy HH:mm");
            return TimestampUtc;
        }
    }

    public string Encode()
    {
        var fields = new[]
        {
            "v2",
            OperationId ?? "",
            BatchId ?? "",
            Sequence.ToString(),
            TimestampUtc ?? "",
            MachineId ?? "",
            UserSid ?? "",
            Scope ?? "User",
            TargetId ?? "",
            ActionType ?? "",
            Label ?? "",
            PreStateType ?? "String",
            PreState ?? "",
            PostStateExpected ?? "",
            PostStateObserved ?? "",
            CatalogVersion ?? "",
            Status ?? "",
            Irreversible ? "1" : "0",
            DependsOnOperationId ?? ""
        };
        string payload = string.Join("|", fields.Select(x => Convert.ToBase64String(Encoding.UTF8.GetBytes(x))));
        string checksum = ComputeHash(payload);
        return payload + "#" + checksum;
    }

    public static bool TryDecode(string line, out JournalEntry entry)
    {
        entry = null;
        if (string.IsNullOrWhiteSpace(line)) return false;

        try
        {
            int hashIdx = line.LastIndexOf('#');
            if (hashIdx > 0)
            {
                string payload = line.Substring(0, hashIdx);
                string expectedHash = line.Substring(hashIdx + 1);
                if (!string.Equals(ComputeHash(payload), expectedHash, StringComparison.OrdinalIgnoreCase))
                    return false;

                var a = payload.Split('|').Select(x => Encoding.UTF8.GetString(Convert.FromBase64String(x))).ToArray();
                if (a.Length < 19 || a[0] != "v2") return false;
                if (!int.TryParse(a[3], out int seq)) return false;

                entry = new JournalEntry
                {
                    OperationId = a[1],
                    BatchId = a[2],
                    Sequence = seq,
                    TimestampUtc = a[4],
                    MachineId = a[5],
                    UserSid = a[6],
                    Scope = a[7],
                    TargetId = a[8],
                    ActionType = a[9],
                    Label = a[10],
                    PreStateType = a[11],
                    PreState = a[12],
                    PostStateExpected = a[13],
                    PostStateObserved = a[14],
                    CatalogVersion = a[15],
                    Status = a[16],
                    Irreversible = a[17] == "1",
                    DependsOnOperationId = a[18]
                };
                return !string.IsNullOrWhiteSpace(entry.OperationId) && !string.IsNullOrWhiteSpace(entry.TargetId);
            }
            else
            {
                // Legacy v1 migration (6 fields)
                var a = line.Split('|').Select(x => Encoding.UTF8.GetString(Convert.FromBase64String(x))).ToArray();
                if (a.Length != 6) return false;
                entry = new JournalEntry
                {
                    OperationId = Guid.NewGuid().ToString("D"),
                    BatchId = "legacy-v1",
                    Sequence = 0,
                    TimestampUtc = DateTime.UtcNow.ToString("O"),
                    TargetId = a[0],
                    ActionType = "legacy",
                    PreState = a[1],
                    PostStateExpected = a[2],
                    PostStateObserved = a[2],
                    Label = a[3],
                    Status = a[4],
                    CatalogVersion = "7.0.0.2"
                };
                return true;
            }
        }
        catch
        {
            return false;
        }
    }

    private static string ComputeHash(string s)
    {
        using (var sha = SHA256.Create())
        {
            var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(s));
            return BitConverter.ToString(bytes, 0, 8).Replace("-", "").ToLowerInvariant();
        }
    }
}

public class JournalStore
{
    public string FilePath { get; }
    public string BackupPath => FilePath + ".bak";
    public string TempPath => FilePath + ".tmp";
    public List<JournalEntry> Entries { get; private set; } = new List<JournalEntry>();
    public bool RecoveredFromBackup { get; private set; }
    public int CorruptedLinesSkipped { get; private set; }
    public string MachineId { get; }
    public string UserSid { get; }

    public JournalStore(string filePath, string machineId = null, string userSid = null)
    {
        FilePath = filePath;
        MachineId = machineId ?? GetLocalMachineId();
        UserSid = userSid ?? GetCurrentUserSid();
    }

    public static string GetLocalMachineId()
    {
        try
        {
            using (var sha = SHA256.Create())
            {
                var raw = Environment.MachineName + "|" + Environment.OSVersion.VersionString;
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(raw));
                return BitConverter.ToString(hash, 0, 8).Replace("-", "").ToLowerInvariant();
            }
        }
        catch { return "unknown-machine"; }
    }

    public static string GetCurrentUserSid()
    {
        try
        {
#if NET48
            return WindowsIdentity.GetCurrent()?.User?.Value ?? Environment.UserName;
#else
            return OperatingSystem.IsWindows() ? (WindowsIdentity.GetCurrent()?.User?.Value ?? Environment.UserName) : Environment.UserName;
#endif
        }
        catch { return "unknown-user"; }
    }

    public void Load()
    {
        RecoveredFromBackup = false;
        CorruptedLinesSkipped = 0;
        Entries = new List<JournalEntry>();

        if (!File.Exists(FilePath) && !File.Exists(BackupPath)) return;

        if (File.Exists(FilePath))
        {
            if (TryReadFile(FilePath, out var parsed, out int skipped) && skipped == 0)
            {
                Entries = parsed;
                return;
            }
            CorruptedLinesSkipped = skipped;
            // Primary is corrupted or truncated -> attempt backup recovery!
            if (File.Exists(BackupPath) && TryReadFile(BackupPath, out var backupParsed, out int bakSkipped) && bakSkipped == 0)
            {
                Entries = backupParsed;
                RecoveredFromBackup = true;
                Save(); // heal primary
                return;
            }
            // If backup also missing/corrupt, keep valid lines or fail safe
            if (parsed.Count > 0)
            {
                Entries = parsed;
                return;
            }
            throw new IOException("Diário corrompido e sem cópia de segurança válida. Operações bloqueadas até reconciliação.");
        }
        else if (File.Exists(BackupPath))
        {
            if (TryReadFile(BackupPath, out var backupParsed, out int bakSkipped) && bakSkipped == 0)
            {
                Entries = backupParsed;
                RecoveredFromBackup = true;
                Save();
            }
            else
            {
                throw new IOException("Cópia de segurança do diário corrompida.");
            }
        }
    }

    private static bool TryReadFile(string path, out List<JournalEntry> list, out int skipped)
    {
        list = new List<JournalEntry>();
        skipped = 0;
        try
        {
            var lines = File.ReadAllLines(path, Encoding.UTF8);
            foreach (var raw in lines)
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                if (JournalEntry.TryDecode(raw, out var entry))
                    list.Add(entry);
                else
                    skipped++;
            }
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Save()
    {
        var dir = Path.GetDirectoryName(FilePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var encoded = Entries.Select(e => e.Encode()).ToArray();
        // Write completely and flush to disk before replacing primary
        using (var fs = new FileStream(TempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var sw = new StreamWriter(fs, new UTF8Encoding(false)))
        {
            foreach (var line in encoded) sw.WriteLine(line);
            sw.Flush();
            fs.Flush(true);
        }

        if (File.Exists(FilePath))
            File.Replace(TempPath, FilePath, BackupPath, true);
        else
            File.Move(TempPath, FilePath);
    }

    public bool HasIndeterminateForTarget(string targetId)
    {
        return Entries.Any(e =>
            string.Equals(e.TargetId, targetId, StringComparison.OrdinalIgnoreCase) &&
            (e.Status == "Aguardando verificação" || e.Status == "Pendente"));
    }

    public JournalEntry RecordIntent(
        string targetId,
        string actionType,
        string label,
        string preStateType,
        string preState,
        string expectedPostState,
        string scope = "User",
        string batchId = "",
        int sequence = 0,
        bool irreversible = false,
        string dependsOnOpId = "")
    {
        if (HasIndeterminateForTarget(targetId))
            throw new InvalidOperationException($"O alvo '{targetId}' possui operação pendente ou indeterminada. Reconcilie o estado no Histórico antes de gravar novamente.");

        var entry = new JournalEntry
        {
            OperationId = Guid.NewGuid().ToString("D"),
            BatchId = string.IsNullOrEmpty(batchId) ? Guid.NewGuid().ToString("N").Substring(0, 8) : batchId,
            Sequence = sequence,
            TimestampUtc = DateTime.UtcNow.ToString("O"),
            MachineId = MachineId,
            UserSid = UserSid,
            Scope = scope,
            TargetId = targetId,
            ActionType = actionType,
            Label = label,
            PreStateType = preStateType,
            PreState = preState,
            PostStateExpected = expectedPostState,
            PostStateObserved = "",
            CatalogVersion = Rules.CatalogVersion,
            Status = irreversible ? "Irreversível" : "Pendente",
            Irreversible = irreversible,
            DependsOnOperationId = dependsOnOpId ?? ""
        };

        Entries.Insert(0, entry);
        // MUST persist intention BEFORE touching Windows! If disk is full or write fails, roll back memory and abort.
        try
        {
            Save();
        }
        catch
        {
            Entries.Remove(entry);
            throw new IOException("Falha ao gravar intenção no diário (disco cheio ou permissão negada). Nenhuma alteração foi escrita no Windows.");
        }
        return entry;
    }

    public void Complete(JournalEntry entry, string observedState, string status)
    {
        entry.PostStateObserved = observedState ?? "";
        entry.Status = status;
        Save();
    }

    public int ClearErrorEntries()
    {
        int removed = Entries.RemoveAll(e =>
            e.Status == "Falhou" ||
            e.Status == "Recusado" ||
            e.Status == "Conflito externo" ||
            e.Status == "Ignorado" ||
            e.Status == "Aguardando verificação" ||
            e.Status == "Pendente");
        if (removed > 0) Save();
        return removed;
    }

    public int ClearAllEntries()
    {
        int removed = Entries.Count;
        Entries.Clear();
        try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
        try { if (File.Exists(BackupPath)) File.Delete(BackupPath); } catch { }
        try { if (File.Exists(TempPath)) File.Delete(TempPath); } catch { }
        return removed;
    }

    public string GetDiskSizeLabel()
    {
        long bytes = 0;
        try { if (File.Exists(FilePath)) bytes += new FileInfo(FilePath).Length; } catch { }
        try { if (File.Exists(BackupPath)) bytes += new FileInfo(BackupPath).Length; } catch { }
        if (bytes < 1024) return $"{bytes} B";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:F1} KB";
        return $"{bytes / (1024.0 * 1024.0):F2} MB";
    }

    // P0 #1: Enforce target-level chaining on Undo (cannot undo an older change on the SAME target if a newer un-restored change exists on that target; independent targets A & B remain undoable in any order!)
    public string ValidateUndoOrder(JournalEntry targetEntry, string currentObservedState)
    {
        if (targetEntry == null) return "Registro de operação inválido.";
        if (targetEntry.Irreversible) return "Esta ação é irreversível (ex.: exclusão definitiva ou fechamento de programa).";
        if (targetEntry.Status == "Restaurado") return "Este item já foi restaurado.";

        // Check if this entry belongs to a different machine or user (for user-scoped items)
        if (!string.IsNullOrEmpty(targetEntry.MachineId) && !string.Equals(targetEntry.MachineId, MachineId, StringComparison.OrdinalIgnoreCase))
            return "Este registro pertence a outro computador e não pode ser revertido automaticamente.";

        if (targetEntry.Scope == "User" && !string.IsNullOrEmpty(targetEntry.UserSid) &&
            !string.Equals(targetEntry.UserSid, UserSid, StringComparison.OrdinalIgnoreCase))
            return "Este registro pertence a outra conta de usuário.";

        // Check if there is a NEWER un-restored operation on the SAME target
        int idx = Entries.IndexOf(targetEntry);
        if (idx > 0)
        {
            for (int i = 0; i < idx; i++)
            {
                var newer = Entries[i];
                if (string.Equals(newer.TargetId, targetEntry.TargetId, StringComparison.OrdinalIgnoreCase) &&
                    newer.Status != "Restaurado" && newer.Status != "Falhou" && newer.Status != "Recusado" && newer.Status != "Ignorado")
                {
                    return $"Existe uma alteração mais recente para '{targetEntry.TargetId}' ({newer.Label}). Reverta a mais recente primeiro.";
                }
            }
        }

        // Check if another active entry explicitly depends on this operation (e.g., power settings on Ignite plan before switching plan away)
        var dependent = Entries.FirstOrDefault(e =>
            e.DependsOnOperationId == targetEntry.OperationId &&
            e.Status != "Restaurado" && e.Status != "Falhou" && e.Status != "Recusado" && e.Status != "Ignorado");
        if (dependent != null)
            return $"O ajuste '{dependent.Label}' depende desta operação. Reverta-o primeiro.";

        // Compare current state against expected post-state (detect external modification)
        if (currentObservedState != null &&
            !Rules.CanUndo(targetEntry.PreState, currentObservedState) &&
            !Rules.CanUndo(targetEntry.PostStateExpected, currentObservedState))
        {
            return $"Alteração externa detectada em '{targetEntry.Label}' (esperado '{targetEntry.PostStateExpected}', atual '{currentObservedState}'). Nenhum valor foi sobrescrito.";
        }

        return null; // OK
    }
}
