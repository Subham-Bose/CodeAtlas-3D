using CodeAtlas.Application.Analyzers;
using CodeAtlas.Application.Tests.Infrastructure;

namespace CodeAtlas.Application.Tests.Analyzers
{
    public class ModelAnalyzerTests
    {
        private const string Source = """
            namespace Sample;

            public record OrderDto(int Id, decimal Total);

            public class Customer
            {
                public int Id { get; set; }
                public string Name { get; set; } = "";
                public override string ToString() => Name;
            }

            public enum OrderStatus { New, Paid }

            public class EmailSettings { public string Host { get; set; } = ""; }

            public class OrderNotFoundException : System.Exception { }

            public interface IClock { }

            public class PriceCalculator
            {
                public decimal Rate { get; set; }
                public decimal Calculate(decimal amount) => amount * Rate;
            }

            public class Report(IClock clock)
            {
                public string Title { get; set; } = "";
            }

            public static class Constants
            {
                public const int Max = 10;
            }
            """;

        private readonly TestCompilation _compilation = TestCompilation.Create(Source);

        [Fact]
        public void Source_compiles()
        {
            Assert.Empty(_compilation.Errors());
        }

        [Theory]
        [InlineData("OrderDto", "Record")]
        [InlineData("Customer", "Data model")]
        [InlineData("OrderStatus", "Enum")]
        [InlineData("EmailSettings", "Options")]
        [InlineData("OrderNotFoundException", "Exception")]
        public void Recognises_data_shapes(string typeName, string expectedDetail)
        {
            var role = ModelAnalyzer.TryClassify(_compilation.Type(typeName));

            Assert.NotNull(role);
            Assert.Equal(ComponentRoles.Model, role.Role);
            Assert.Equal(expectedDetail, role.Detail);
        }

        [Theory]
        [InlineData("PriceCalculator")] // has behaviour
        [InlineData("Report")]          // takes a service
        [InlineData("IClock")]          // interface
        [InlineData("Constants")]       // static
        public void Leaves_behavioural_types_alone(string typeName)
        {
            Assert.Null(ModelAnalyzer.TryClassify(_compilation.Type(typeName)));
        }
    }
}
