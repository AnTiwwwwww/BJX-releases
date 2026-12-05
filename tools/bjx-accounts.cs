using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;

// Credentials remain in memory. Never serialize this type into a pipeline or a log.
internal sealed class BjxAccount
{
    internal string Account { get; private set; }
    internal string Password { get; private set; }
    internal string Server { get; private set; }
    internal string Character { get; private set; }
    internal int Row { get; private set; }
    internal bool AmbiguousCharacter { get; private set; }

    internal BjxAccount(string account, string password, string server, string character, int row, bool ambiguousCharacter = false)
    {
        Account = account;
        Password = password;
        Server = server;
        Character = character;
        Row = row;
        AmbiguousCharacter = ambiguousCharacter;
    }

    public override string ToString()
    {
        return "BJX account row " + Row.ToString(CultureInfo.InvariantCulture);
    }
}

internal static class BjxAccounts
{
    private const int MaxFileBytes = 1024 * 1024;
    private const int MaxFieldChars = 4096;
    private const int MaxRecords = 10001; // Header plus up to 10,000 account records.

    // Row means CSV record number after the header, starting at 1. A quoted
    // multiline note is one record; a blank record retains its position.
    internal static BjxAccount ReadRow(string csvPath, int row)
    {
        if (row < 1 || row >= MaxRecords)
            throw Invalid("账号表行号必须在 1 至 10000 之间（不含表头）。");

        string content = ReadText(csvPath);
        List<string[]> records = Parse(content);
        if (records.Count == 0)
            throw Invalid("账号表为空，请使用 accounts.example.csv 的表头。");

        string[] header = records[0];
        var columns = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string name in header)
        {
            if (name != "账号" && name != "密码" && name != "区服" && name != "角色名称" && name != "备注")
                throw Invalid("账号表列名不正确，请保留模板中的中文列名。");
            if (columns.ContainsKey(name))
                throw Invalid("账号表存在重复列，请检查表头。");
            columns.Add(name, columns.Count);
        }
        foreach (string required in new[] { "账号", "密码", "区服", "角色名称" })
        {
            if (!columns.ContainsKey(required))
                throw Invalid("账号表缺少必要列：账号、密码、区服、角色名称。");
        }

        // Validate the entire shape, rather than silently selecting a shifted row.
        for (int index = 1; index < records.Count; index++)
        {
            if (!IsBlank(records[index]) && records[index].Length != header.Length)
                throw Invalid("账号表某行列数与表头不一致，请检查逗号和引号。");
        }
        if (row >= records.Count)
            throw Invalid("账号表没有所选行，请检查任务中的账号行号。");
        string[] selected = records[row];
        if (IsBlank(selected))
            throw Invalid("所选账号行为空，请填写资料或选择其他行。");

        string account = selected[columns["账号"]];
        string password = selected[columns["密码"]];
        string server = selected[columns["区服"]];
        string character = selected[columns["角色名称"]];
        CheckInput(account, 256);
        CheckInput(password, 256);
        CheckInput(server, 128);
        CheckInput(character, 128);
        if (string.IsNullOrWhiteSpace(account) || password.Length == 0 ||
            string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(character))
            throw Invalid("所选行的账号、密码、区服和角色名称都必须填写。");

        // Account and password are deliberately not trimmed or parsed as numbers.
        bool ambiguous = false;
        for (int index = 1; index < records.Count; index++)
        {
            string[] other = records[index];
            if (index != row && !IsBlank(other) && other[columns["角色名称"]].Trim() == character.Trim() &&
                (other[columns["区服"]].Trim() != server.Trim() || other[columns["账号"]] != account))
                ambiguous = true;
        }
        return new BjxAccount(account, password, server.Trim(), character.Trim(), row, ambiguous);
    }

    // Excel may save CSV in the system Chinese code page. Prefer an explicit
    // UTF-8 / UTF-16LE BOM, then strict BOM-less UTF-8, GB18030 and GBK. Every
    // accepted decoding must round-trip byte-for-byte; ReadRow still requires
    // the exact complete Chinese header before exposing any selected record.
    // This reads the source as-is and never converts or rewrites the CSV file.
    private static string ReadText(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            throw Invalid("账号表路径为空。");
        byte[] bytes;
        try
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > MaxFileBytes)
                    throw Invalid("账号表过大，最多支持 1 MB。");
                bytes = new byte[(int)stream.Length];
                int position = 0;
                while (position < bytes.Length)
                {
                    int count = stream.Read(bytes, position, bytes.Length - position);
                    if (count == 0) throw Invalid("账号表读取不完整，请保存文件后重试。");
                    position += count;
                }
            }
        }
        catch (IOException) { throw Invalid("无法读取账号表，请确认文件存在且未被占用。"); }
        catch (UnauthorizedAccessException) { throw Invalid("无法读取账号表，请检查文件权限。"); }
        catch (SecurityException) { throw Invalid("无法读取账号表，请检查文件权限。"); }
        catch (ArgumentException) { throw Invalid("账号表路径无效。"); }
        catch (NotSupportedException) { throw Invalid("账号表路径无效。"); }

        try
        {
            string content;
            if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf)
            {
                content = DecodeExact(new UTF8Encoding(false, true), bytes, 3);
                if (content != null) return content;
                throw Invalid("账号表 UTF-8 BOM 与正文编码不一致，请重新保存为 CSV UTF-8。");
            }
            if (bytes.Length >= 2 && bytes[0] == 0xff && bytes[1] == 0xfe)
            {
                content = DecodeExact(new UnicodeEncoding(false, false, true), bytes, 2);
                if (content != null) return content;
                throw Invalid("账号表 UTF-16LE 内容不完整，请重新保存为 CSV UTF-8。");
            }
            if (bytes.Length >= 2 && bytes[0] == 0xfe && bytes[1] == 0xff)
                throw Invalid("账号表暂不支持 UTF-16BE，请重新保存为 CSV UTF-8。");

            content = DecodeExact(new UTF8Encoding(false, true), bytes, 0);
            if (content != null) return content;
            foreach (int codePage in new[] { 54936, 936 })
            {
                Encoding encoding;
                try
                {
                    encoding = Encoding.GetEncoding(codePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
                }
                catch (ArgumentException) { continue; }
                catch (NotSupportedException) { continue; }
                content = DecodeExact(encoding, bytes, 0);
                if (content != null) return content;
            }
            throw Invalid("账号表编码无效；支持 UTF-8、带 BOM 的 UTF-16LE，以及 GB18030/GBK CSV。");
        }
        finally
        {
            Array.Clear(bytes, 0, bytes.Length);
        }
    }

    private static string DecodeExact(Encoding encoding, byte[] bytes, int offset)
    {
        byte[] roundTrip = null;
        try
        {
            string content = encoding.GetString(bytes, offset, bytes.Length - offset);
            roundTrip = encoding.GetBytes(content);
            if (roundTrip.Length != bytes.Length - offset) return null;
            for (int index = 0; index < roundTrip.Length; index++)
                if (roundTrip[index] != bytes[index + offset]) return null;
            return content;
        }
        catch (DecoderFallbackException) { return null; }
        catch (EncoderFallbackException) { return null; }
        finally
        {
            if (roundTrip != null) Array.Clear(roundTrip, 0, roundTrip.Length);
        }
    }

    private static List<string[]> Parse(string content)
    {
        var records = new List<string[]>();
        var fields = new List<string>();
        var field = new StringBuilder();
        bool quoted = false;
        bool closedQuote = false;
        bool touched = false;
        for (int index = 0; index < content.Length; index++)
        {
            char value = content[index];
            if (quoted)
            {
                if (value == '"')
                {
                    if (index + 1 < content.Length && content[index + 1] == '"')
                    {
                        Append(field, '"');
                        index++;
                    }
                    else { quoted = false; closedQuote = true; }
                }
                else Append(field, value);
                continue;
            }
            if (value == ',' || value == '\r' || value == '\n')
            {
                fields.Add(field.ToString());
                field.Length = 0;
                closedQuote = false;
                touched = true;
                if (value != ',')
                {
                    AddRecord(records, fields);
                    touched = false;
                    if (value == '\r' && index + 1 < content.Length && content[index + 1] == '\n') index++;
                }
                else if (fields.Count > 5)
                    throw Invalid("账号表列数过多，请检查逗号是否正确加引号。");
            }
            else if (closedQuote)
                throw Invalid("账号表引号格式错误，结束引号后只能是逗号或换行。");
            else if (value == '"')
            {
                if (field.Length != 0)
                    throw Invalid("账号表引号格式错误，请使用标准 CSV 格式。");
                quoted = true;
                touched = true;
            }
            else
            {
                Append(field, value);
                touched = true;
            }
        }
        if (quoted) throw Invalid("账号表存在未闭合的引号，请检查 CSV 格式。");
        if (touched || fields.Count != 0)
        {
            fields.Add(field.ToString());
            AddRecord(records, fields);
        }
        return records;
    }

    private static void Append(StringBuilder field, char value)
    {
        if (field.Length >= MaxFieldChars)
            throw Invalid("账号表单元格过长，最多支持 4096 个字符。");
        field.Append(value);
    }

    private static void AddRecord(List<string[]> records, List<string> fields)
    {
        if (records.Count >= MaxRecords)
            throw Invalid("账号表最多支持 10000 行资料。");
        records.Add(fields.ToArray());
        fields.Clear();
    }

    private static bool IsBlank(string[] fields)
    {
        foreach (string field in fields)
            if (!string.IsNullOrWhiteSpace(field)) return false;
        return true;
    }

    private static void CheckInput(string value, int maximum)
    {
        if (value.Length > maximum)
            throw Invalid("所选行字段过长：账号和密码最多 256 字符，区服和角色最多 128 字符。");
        foreach (char letter in value)
        {
            UnicodeCategory category = char.GetUnicodeCategory(letter);
            if (char.IsControl(letter) || category == UnicodeCategory.Format ||
                category == UnicodeCategory.LineSeparator || category == UnicodeCategory.ParagraphSeparator)
                throw Invalid("所选行含有换行、控制字符或不可见格式字符，请检查输入字段。");
        }
    }

    private static FormatException Invalid(string message)
    {
        // Do not attach a source exception: it may contain a path or CSV cell.
        return new FormatException(message);
    }
}
