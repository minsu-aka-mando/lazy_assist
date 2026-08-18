using Xunit;
using LazyAssist.Core.Parser;
using LazyAssist.Core.Models;
using System.Linq;

namespace LazyAssist.Tests
{
    public class CppParserTests
    {
        private readonly CppParser _parser = new CppParser();

        [Fact]
        public void Parse_FunctionDefinitionAndDeclaration_ExtractsSymbols()
        {
            string code = @"
                class Calculator {
                public:
                    int Add(int a, int b);
                };

                int Calculator::Add(int a, int b) {
                    return a + b;
                }

                void GlobalPrint(const char* msg) {
                    // print msg
                }
            ";

            var symbols = _parser.Parse("Calculator.cpp", code);

            Assert.NotEmpty(symbols);

            var decl = symbols.FirstOrDefault(s => s.Name == "Add" && s.Kind == SymbolKind.FunctionDeclaration);
            Assert.NotNull(decl);

            var def = symbols.FirstOrDefault(s => s.Name == "Add" && s.Kind == SymbolKind.FunctionDefinition);
            Assert.NotNull(def);
            Assert.Equal("Calculator", def.Scope);

            var globalFunc = symbols.FirstOrDefault(s => s.Name == "GlobalPrint");
            Assert.NotNull(globalFunc);
            Assert.Equal(SymbolKind.FunctionDefinition, globalFunc.Kind);
        }

        [Fact]
        public void Parse_ClassAndMacro_ExtractsClassAndMacro()
        {
            string code = @"
                #define MAX_BUFFER_SIZE 1024

                class Engine {
                };

                struct Vector3 {
                };
            ";

            var symbols = _parser.Parse("Engine.h", code);

            var macro = symbols.FirstOrDefault(s => s.Name == "MAX_BUFFER_SIZE");
            Assert.NotNull(macro);
            Assert.Equal(SymbolKind.Macro, macro.Kind);

            var cls = symbols.FirstOrDefault(s => s.Name == "Engine");
            Assert.NotNull(cls);
            Assert.Equal(SymbolKind.Class, cls.Kind);

            var str = symbols.FirstOrDefault(s => s.Name == "Vector3");
            Assert.NotNull(str);
            Assert.Equal(SymbolKind.Struct, str.Kind);
        }

        [Fact]
        public void Parse_MultiLineFunctionDefinition_ExtractsAsFunctionDefinition()
        {
            string code = @"
                void Player::Move(float speed)
                {
                    m_speed = speed;
                }

                Player::Player(int id)
                    : m_id(id)
                {
                }

                int ComputeTotal(int count)
                {
                    return count * 10;
                }
            ";

            var symbols = _parser.Parse("Player.cpp", code);

            var moveDef = symbols.FirstOrDefault(s => s.Name == "Move");
            Assert.NotNull(moveDef);
            Assert.Equal(SymbolKind.FunctionDefinition, moveDef.Kind);
            Assert.Equal("Player", moveDef.Scope);

            var ctorDef = symbols.FirstOrDefault(s => s.Name == "Player" && s.Kind == SymbolKind.FunctionDefinition);
            Assert.NotNull(ctorDef);
            Assert.Equal("Player", ctorDef.Scope);

            var computeDef = symbols.FirstOrDefault(s => s.Name == "ComputeTotal");
            Assert.NotNull(computeDef);
            Assert.Equal(SymbolKind.FunctionDefinition, computeDef.Kind);
        }
    }
}
