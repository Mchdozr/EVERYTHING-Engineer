using EstokDemo.API.Common;
using Xunit;

namespace EstokDemo.Tests.Unit.Common;

public sealed class CsvCellEncoderTests
{
    [Theory]
    [InlineData("=SUM(A1:A2)", "\"'=SUM(A1:A2)\"")]
    [InlineData("+cmd", "\"'+cmd\"")]
    [InlineData("-1+2", "\"'-1+2\"")]
    [InlineData("@formula", "\"'@formula\"")]
    [InlineData("\tformula", "\"'\tformula\"")]
    [InlineData("\rformula", "\"'\rformula\"")]
    public void Encode_ShouldPreventSpreadsheetFormulaInjection(string value, string expected)
    {
        Assert.Equal(expected, CsvCellEncoder.Encode(value));
    }

    [Fact]
    public void Encode_ShouldFollowRfc4180Quoting()
    {
        Assert.Equal("\"satır 1\r\n\"\"satır 2\"\"\"", CsvCellEncoder.Encode("satır 1\r\n\"satır 2\""));
    }
}
