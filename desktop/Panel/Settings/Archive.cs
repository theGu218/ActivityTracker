using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;

namespace ActivityTracker;

// 后台先提交待保存记录。界面只在导出时短暂打开独立的只读连接。
internal static class Archive
{
    internal static void Write(string source, string target, DateOnly? first, DisplayOptions display)
    {
        if (!Path.IsPathFullyQualified(source) || !File.Exists(source))
            throw new IOException("没有可导出的本地数据库。");
        using var input = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = source,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
            DefaultTimeout = 5
        }.ToString());
        input.Open();
        using var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        if (first == null)
        {
            file.Close();
            using var output = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = target,
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false
            }.ToString());
            output.Open();
            input.BackupDatabase(output);
            using var verify = output.CreateCommand();
            verify.CommandText = "PRAGMA quick_check";
            if (verify.ExecuteScalar() as string != "ok") throw new IOException("备份完整性校验失败。");
            return;
        }

        using var csv = new StreamWriter(file, new UTF8Encoding(true));
        csv.WriteLine("日期,应用标识,应用名称,分类,专注毫秒,音频毫秒,挂机毫秒");
        using var cmd = input.CreateCommand();
        cmd.CommandText = """
            SELECT day,app,focus,audio,standby FROM usage
            WHERE day BETWEEN @first AND @last ORDER BY day,app
            """;
        cmd.Parameters.AddWithValue("@first", first.Value);
        cmd.Parameters.AddWithValue("@last", DateOnly.FromDateTime(DateTime.Today));
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var key = reader.GetString(1);
            var label = Overview.Describe(key, display);
            csv.WriteLine($"{Cell(reader.GetString(0))},{Cell(key)},{Cell(label.Name)},{Cell(label.Category)}," +
                $"{reader.GetInt64(2)},{reader.GetInt64(3)},{reader.GetInt64(4)}");
        }
    }

    private static string Cell(string value)
    {
        var clean = value.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ').Trim();
        if (clean.Length > 0 && "=+-@".Contains(clean[0])) clean = "'" + clean;
        return "\"" + clean.Replace("\"", "\"\"") + "\"";
    }
}
