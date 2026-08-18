using Xunit;
using LazyAssist.Core.Services;

namespace LazyAssist.Tests
{
    public class HeaderCppSwitcherTests
    {
        private readonly HeaderCppSwitcher _switcher = new HeaderCppSwitcher();

        [Theory]
        [InlineData("main.cpp", true)]
        [InlineData("test.c", true)]
        [InlineData("test.cc", true)]
        [InlineData("test.cxx", true)]
        [InlineData("header.h", false)]
        public void IsSourceFile_CorrectlyIdentifies(string fileName, bool expected)
        {
            Assert.Equal(expected, HeaderCppSwitcher.IsSourceFile(fileName));
        }

        [Theory]
        [InlineData("header.h", true)]
        [InlineData("header.hpp", true)]
        [InlineData("header.hxx", true)]
        [InlineData("main.cpp", false)]
        public void IsHeaderFile_CorrectlyIdentifies(string fileName, bool expected)
        {
            Assert.Equal(expected, HeaderCppSwitcher.IsHeaderFile(fileName));
        }

        [Fact]
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        public void GetCounterpartFilePath_SameDirectory_FindsCppFromHeader()
        {
            string header = @"C:\project\MyClass.h";
            string expectedCpp = @"C:\project\MyClass.cpp";

            var counterpart = _switcher.GetCounterpartFilePath(header, path => path.Equals(expectedCpp, System.StringComparison.OrdinalIgnoreCase));

            Assert.Equal(expectedCpp, counterpart);
        }

        [Fact]
        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        public void GetCounterpartFilePath_SiblingDirectory_FindsIncludeFromSrc()
        {
            string srcPath = @"C:\project\src\MyClass.cpp";
            string expectedHeader = @"C:\project\include\MyClass.h";

            var counterpart = _switcher.GetCounterpartFilePath(srcPath, path => path.Equals(expectedHeader, System.StringComparison.OrdinalIgnoreCase));

            Assert.Equal(expectedHeader, counterpart);
        }
    }
}
