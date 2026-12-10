using System.ComponentModel.DataAnnotations;
using System.Reflection;
using BarberLoyalty.Web.Data;
using BarberLoyalty.Web.Services;

namespace BarberLoyalty.Tests.Accounts;

public class CustomerNameTests
{
    [Theory]
    [InlineData("Anna", "Anna")]
    [InlineData("  Anna   de  Vries ", "Anna de Vries")]
    [InlineData("Zoë-Marie O'Neil", "Zoë-Marie O'Neil")]
    [InlineData("A\tB\nC", "A B C")]
    [InlineData("A\u0007B", "A B")]
    [InlineData("", "")]
    [InlineData("   \t ", "")]
    [InlineData(null, "")]
    public void A_name_is_tidied(string? typed, string expected)
    {
        Assert.Equal(expected, CustomerName.Clean(typed));
    }

    [Fact]
    public void The_longest_name_is_the_length_of_the_database_column()
    {
        var column = typeof(ApplicationUser).GetProperty(nameof(ApplicationUser.Name))!
            .GetCustomAttribute<MaxLengthAttribute>()!;

        Assert.Equal(CustomerName.MaxLength, column.Length);
    }
}
