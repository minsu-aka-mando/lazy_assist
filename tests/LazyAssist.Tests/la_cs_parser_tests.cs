using System;
using System.IO;
using System.Linq;
using Xunit;
using LazyAssist.Core.Database;
using LazyAssist.Core.Models;
using LazyAssist.Core.Parser;
using LazyAssist.Core.Services;

namespace LazyAssist.Tests
{
    public class CsParserTests
    {
        private readonly CsParser _parser = new CsParser();

        [Fact]
        public void Parse_CSharpClassInterfaceAndMethods_ExtractsSymbols()
        {
            string code = @"
                namespace MyApp.Services
                {
                    public interface IUserService
                    {
                        Task<User> GetUserAsync(int id);
                    }

                    public class UserService : IUserService
                    {
                        public int TimeoutMs { get; set; }

                        public async Task<User> GetUserAsync(int id)
                        {
                            return await Task.FromResult(new User());
                        }
                    }
                }
            ";

            var symbols = _parser.Parse("UserService.cs", code);

            Assert.NotEmpty(symbols);

            var ns = symbols.FirstOrDefault(s => s.Kind == SymbolKind.Namespace && s.Name == "MyApp.Services");
            Assert.NotNull(ns);

            var iface = symbols.FirstOrDefault(s => s.Kind == SymbolKind.Interface && s.Name == "IUserService");
            Assert.NotNull(iface);

            var cls = symbols.FirstOrDefault(s => s.Kind == SymbolKind.Class && s.Name == "UserService");
            Assert.NotNull(cls);

            var prop = symbols.FirstOrDefault(s => s.Kind == SymbolKind.Property && s.Name == "TimeoutMs");
            Assert.NotNull(prop);

            var declMethod = symbols.FirstOrDefault(s => s.Kind == SymbolKind.FunctionDeclaration && s.Name == "GetUserAsync");
            Assert.NotNull(declMethod);

            var defMethod = symbols.FirstOrDefault(s => s.Kind == SymbolKind.FunctionDefinition && s.Name == "GetUserAsync");
            Assert.NotNull(defMethod);
        }
    }

    public class CsNavigationTests : IDisposable
    {
        private readonly string _tempDbFile;
        private readonly SymbolDatabase _db;
        private readonly SymbolIndexerService _service;

        public CsNavigationTests()
        {
            _tempDbFile = Path.Combine(Path.GetTempPath(), $"lazyassist_cs_test_{Guid.NewGuid():N}.db");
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
        public void CSharp_GoToDefinitionAndImplementation_FindsCorrectSymbols()
        {
            string interfaceFile = @"C:\project\IProductService.cs";
            string interfaceCode = @"
                public interface IProductService {
                    Product GetProduct(int id);
                }
            ";

            string implFile = @"C:\project\ProductService.cs";
            string implCode = @"
                public class ProductService : IProductService {
                    public Product GetProduct(int id) {
                        return new Product();
                    }
                }
            ";

            _service.IndexFile(interfaceFile, interfaceCode);
            _service.IndexFile(implFile, implCode);

            // Go to Definition from interface should find the definition/declaration
            var def = _service.FindDefinition("GetProduct", interfaceFile);
            Assert.NotNull(def);
            Assert.Equal("GetProduct", def.Name);

            // Go to Implementation should prioritize concrete definition in ProductService.cs
            var impl = _service.FindImplementation("GetProduct", interfaceFile);
            Assert.NotNull(impl);
            Assert.Equal(SymbolKind.FunctionDefinition, impl.Kind);
            Assert.Equal(implFile, impl.FilePath);
        }
    }
}
