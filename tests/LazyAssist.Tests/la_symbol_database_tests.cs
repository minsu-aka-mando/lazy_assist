using System;
using System.IO;
using Xunit;
using LazyAssist.Core.Database;
using LazyAssist.Core.Models;
using LazyAssist.Core.Services;

namespace LazyAssist.Tests
{
    public class SymbolDatabaseTests : IDisposable
    {
        private readonly string _tempDbFile;
        private readonly SymbolDatabase _db;

        public SymbolDatabaseTests()
        {
            _tempDbFile = Path.Combine(Path.GetTempPath(), $"lazyassist_test_{Guid.NewGuid():N}.db");
            _db = new SymbolDatabase(_tempDbFile);
        }

        public void Dispose()
        {
            _db.Dispose();
            if (File.Exists(_tempDbFile))
            {
                try { File.Delete(_tempDbFile); } catch { }
            }
        }

        [Fact]
        public void UpsertAndQuerySymbols_WorksCorrectly()
        {
            string filePath = @"C:\src\Foo.cpp";
            var symbols = new[]
            {
                new SymbolItem
                {
                    Name = "DoWork",
                    FilePath = filePath,
                    LineNumber = 10,
                    ColumnNumber = 1,
                    Kind = SymbolKind.FunctionDefinition,
                    Signature = "(int x)",
                    Scope = "Foo"
                }
            };

            _db.UpsertFileSymbols(filePath, "hash123", symbols);

            var info = _db.GetFileIndexInfo(filePath);
            Assert.NotNull(info);
            Assert.Equal("hash123", info.ContentHash);

            var queried = _db.GetSymbolsByName("DoWork");
            Assert.Single(queried);
            Assert.Equal("DoWork", queried[0].Name);
            Assert.Equal("Foo", queried[0].Scope);
        }
    }

    public class SymbolIndexerServiceTests : IDisposable
    {
        private readonly string _tempDbFile;
        private readonly SymbolDatabase _db;
        private readonly SymbolIndexerService _service;

        public SymbolIndexerServiceTests()
        {
            _tempDbFile = Path.Combine(Path.GetTempPath(), $"lazyassist_test_{Guid.NewGuid():N}.db");
            _db = new SymbolDatabase(_tempDbFile);
            _service = new SymbolIndexerService(_db);
        }

        public void Dispose()
        {
            _db.Dispose();
            if (File.Exists(_tempDbFile))
            {
                try { File.Delete(_tempDbFile); } catch { }
            }
        }

        [Fact]
        public void IncrementalIndexing_SkipsUnchangedFile()
        {
            string file = @"C:\src\TestFile.cpp";
            string code = "void TestFunc() {}";

            bool indexedFirst = _service.IndexFile(file, code);
            Assert.True(indexedFirst);

            bool indexedSecond = _service.IndexFile(file, code);
            Assert.False(indexedSecond);

            var definition = _service.FindDefinition("TestFunc", file);
            Assert.NotNull(definition);
            Assert.Equal("TestFunc", definition.Name);
        }
    }
}
