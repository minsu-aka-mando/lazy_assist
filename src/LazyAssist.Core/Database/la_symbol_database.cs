using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;
using LazyAssist.Core.Models;

namespace LazyAssist.Core.Database
{
    public class SymbolDatabase : IDisposable
    {
        private readonly string _dbPath;
        private readonly string _connectionString;
        private readonly object _lock = new object();

        public SymbolDatabase(string dbPath)
        {
            _dbPath = dbPath;
            try
            {
                string? dir = System.IO.Path.GetDirectoryName(dbPath);
                if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir))
                {
                    System.IO.Directory.CreateDirectory(dir);
                }

                SQLitePCL.Batteries_V2.Init();
            }
            catch
            {
            }

            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = dbPath,
                Mode = SqliteOpenMode.ReadWriteCreate
            }.ToString();

            InitializeDatabase();
        }

        private SqliteConnection GetConnection()
        {
            try
            {
                string? dir = System.IO.Path.GetDirectoryName(_dbPath);
                if (!string.IsNullOrEmpty(dir) && !System.IO.Directory.Exists(dir))
                {
                    System.IO.Directory.CreateDirectory(dir);
                }
            }
            catch
            {
            }

            var conn = new SqliteConnection(_connectionString);
            conn.Open();
            return conn;
        }

        public const int CurrentSchemaVersion = 2;

        private void InitializeDatabase()
        {
            lock (_lock)
            {
                using var conn = GetConnection();
                using var cmd = conn.CreateCommand();

                cmd.CommandText = "PRAGMA user_version;";
                int dbVersion = Convert.ToInt32(cmd.ExecuteScalar() ?? 0);

                if (dbVersion != 0 && dbVersion != CurrentSchemaVersion)
                {
                    // Schema version mismatch - clean recreate all tables
                    cmd.CommandText = @"
                        DROP TABLE IF EXISTS symbols;
                        DROP TABLE IF EXISTS files;
                    ";
                    cmd.ExecuteNonQuery();
                }

                cmd.CommandText = $@"
                    PRAGMA journal_mode = WAL;
                    PRAGMA user_version = {CurrentSchemaVersion};

                    CREATE TABLE IF NOT EXISTS files (
                        file_path TEXT PRIMARY KEY,
                        last_analyzed TEXT,
                        content_hash TEXT
                    );

                    CREATE TABLE IF NOT EXISTS symbols (
                        id INTEGER PRIMARY KEY AUTOINCREMENT,
                        name TEXT NOT NULL,
                        file_path TEXT NOT NULL,
                        line_number INTEGER NOT NULL,
                        column_number INTEGER NOT NULL,
                        kind INTEGER NOT NULL,
                        signature TEXT,
                        scope TEXT
                    );

                    CREATE INDEX IF NOT EXISTS idx_symbols_name ON symbols(name);
                    CREATE INDEX IF NOT EXISTS idx_symbols_file ON symbols(file_path);
                    CREATE INDEX IF NOT EXISTS idx_symbols_scope ON symbols(scope);
                ";

                cmd.ExecuteNonQuery();
            }
        }

        public FileIndexInfo? GetFileIndexInfo(string filePath)
        {
            lock (_lock)
            {
                using var conn = GetConnection();
                using var cmd = conn.CreateCommand();

                cmd.CommandText = "SELECT file_path, last_analyzed, content_hash FROM files WHERE file_path = @file_path";
                cmd.Parameters.AddWithValue("@file_path", filePath);

                using var reader = cmd.ExecuteReader();
                if (reader.Read())
                {
                    return new FileIndexInfo
                    {
                        FilePath = reader.GetString(0),
                        LastAnalyzed = DateTime.TryParse(reader.GetString(1), out var dt) ? dt : DateTime.MinValue,
                        ContentHash = reader.GetString(2)
                    };
                }

                return null;
            }
        }

        public void UpsertFileSymbols(string filePath, string contentHash, IEnumerable<SymbolItem> symbols)
        {
            lock (_lock)
            {
                using var conn = GetConnection();
                using var tx = conn.BeginTransaction();

                using (var deleteSymbolsCmd = conn.CreateCommand())
                {
                    deleteSymbolsCmd.Transaction = tx;
                    deleteSymbolsCmd.CommandText = "DELETE FROM symbols WHERE file_path = @file_path";
                    deleteSymbolsCmd.Parameters.AddWithValue("@file_path", filePath);
                    deleteSymbolsCmd.ExecuteNonQuery();
                }

                using (var upsertFileCmd = conn.CreateCommand())
                {
                    upsertFileCmd.Transaction = tx;
                    upsertFileCmd.CommandText = @"
                        INSERT INTO files (file_path, last_analyzed, content_hash)
                        VALUES (@file_path, @last_analyzed, @content_hash)
                        ON CONFLICT(file_path) DO UPDATE SET
                            last_analyzed = excluded.last_analyzed,
                            content_hash = excluded.content_hash;
                    ";
                    upsertFileCmd.Parameters.AddWithValue("@file_path", filePath);
                    upsertFileCmd.Parameters.AddWithValue("@last_analyzed", DateTime.UtcNow.ToString("o"));
                    upsertFileCmd.Parameters.AddWithValue("@content_hash", contentHash);
                    upsertFileCmd.ExecuteNonQuery();
                }

                using (var insertSymbolCmd = conn.CreateCommand())
                {
                    insertSymbolCmd.Transaction = tx;
                    insertSymbolCmd.CommandText = @"
                        INSERT INTO symbols (name, file_path, line_number, column_number, kind, signature, scope)
                        VALUES (@name, @file_path, @line_number, @column_number, @kind, @signature, @scope);
                    ";

                    var nameParam = insertSymbolCmd.Parameters.Add("@name", SqliteType.Text);
                    var filePathParam = insertSymbolCmd.Parameters.Add("@file_path", SqliteType.Text);
                    var lineParam = insertSymbolCmd.Parameters.Add("@line_number", SqliteType.Integer);
                    var colParam = insertSymbolCmd.Parameters.Add("@column_number", SqliteType.Integer);
                    var kindParam = insertSymbolCmd.Parameters.Add("@kind", SqliteType.Integer);
                    var sigParam = insertSymbolCmd.Parameters.Add("@signature", SqliteType.Text);
                    var scopeParam = insertSymbolCmd.Parameters.Add("@scope", SqliteType.Text);

                    filePathParam.Value = filePath;

                    foreach (var sym in symbols)
                    {
                        nameParam.Value = sym.Name;
                        lineParam.Value = sym.LineNumber;
                        colParam.Value = sym.ColumnNumber;
                        kindParam.Value = (int)sym.Kind;
                        sigParam.Value = sym.Signature ?? string.Empty;
                        scopeParam.Value = sym.Scope ?? string.Empty;

                        insertSymbolCmd.ExecuteNonQuery();
                    }
                }

                tx.Commit();
            }
        }

        public List<SymbolItem> GetSymbolsByName(string symbolName)
        {
            var results = new List<SymbolItem>();

            lock (_lock)
            {
                using var conn = GetConnection();
                using var cmd = conn.CreateCommand();

                cmd.CommandText = @"
                    SELECT id, name, file_path, line_number, column_number, kind, signature, scope
                    FROM symbols
                    WHERE name = @name
                    ORDER BY kind ASC;
                ";
                cmd.Parameters.AddWithValue("@name", symbolName);

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    results.Add(new SymbolItem
                    {
                        Id = reader.GetInt32(0),
                        Name = reader.GetString(1),
                        FilePath = reader.GetString(2),
                        LineNumber = reader.GetInt32(3),
                        ColumnNumber = reader.GetInt32(4),
                        Kind = (SymbolKind)reader.GetInt32(5),
                        Signature = reader.GetString(6),
                        Scope = reader.GetString(7)
                    });
                }
            }

            return results;
        }

        public List<SymbolItem> GetSymbolsByFilePath(string filePath)
        {
            var results = new List<SymbolItem>();

            lock (_lock)
            {
                using var conn = GetConnection();
                using var cmd = conn.CreateCommand();

                cmd.CommandText = @"
                    SELECT id, name, file_path, line_number, column_number, kind, signature, scope
                    FROM symbols
                    WHERE file_path = @file_path
                    ORDER BY line_number ASC;
                ";
                cmd.Parameters.AddWithValue("@file_path", filePath);

                using var reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    results.Add(new SymbolItem
                    {
                        Id = reader.GetInt32(0),
                        Name = reader.GetString(1),
                        FilePath = reader.GetString(2),
                        LineNumber = reader.GetInt32(3),
                        ColumnNumber = reader.GetInt32(4),
                        Kind = (SymbolKind)reader.GetInt32(5),
                        Signature = reader.GetString(6),
                        Scope = reader.GetString(7)
                    });
                }
            }

            return results;
        }

        public void DeleteFileIndex(string filePath)
        {
            lock (_lock)
            {
                using var conn = GetConnection();
                using var tx = conn.BeginTransaction();

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "DELETE FROM symbols WHERE file_path = @file_path";
                    cmd.Parameters.AddWithValue("@file_path", filePath);
                    cmd.ExecuteNonQuery();
                }

                using (var cmd = conn.CreateCommand())
                {
                    cmd.Transaction = tx;
                    cmd.CommandText = "DELETE FROM files WHERE file_path = @file_path";
                    cmd.Parameters.AddWithValue("@file_path", filePath);
                    cmd.ExecuteNonQuery();
                }

                tx.Commit();
            }
        }

        public void ClearAll()
        {
            lock (_lock)
            {
                using var conn = GetConnection();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "DELETE FROM symbols; DELETE FROM files;";
                cmd.ExecuteNonQuery();
            }
        }

        public void Dispose()
        {
        }
    }
}
