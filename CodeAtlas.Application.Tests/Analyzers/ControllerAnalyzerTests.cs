using CodeAtlas.Application.Analyzers;
using CodeAtlas.Application.Tests.Infrastructure;

namespace CodeAtlas.Application.Tests.Analyzers
{
    public class ControllerAnalyzerTests
    {
        private const string Source = """
            using Microsoft.AspNetCore.Mvc;

            namespace Sample.Controllers;

            [ApiController]
            [Route("api/[controller]")]
            public class UsersController : ControllerBase { }

            public class HomeController : Controller { }

            public class PlainApi : ControllerBase { }

            public abstract class BaseApiController : ControllerBase { }

            [NonController]
            public class HelperController : ControllerBase { }

            public class LegacyPocoController { }

            internal class InternalPocoController { }

            public class UserService { }
            """;

        private readonly TestCompilation _compilation = TestCompilation.Create(Source);

        [Fact]
        public void Source_compiles()
        {
            Assert.Empty(_compilation.Errors());
        }

        [Theory]
        [InlineData("UsersController", "API controller")]
        [InlineData("HomeController", "MVC controller")]
        [InlineData("PlainApi", "API controller")]
        [InlineData("LegacyPocoController", "Controller")]
        public void Recognises_controllers(string typeName, string expectedDetail)
        {
            var role = ControllerAnalyzer.TryClassify(_compilation.Type(typeName));

            Assert.NotNull(role);
            Assert.Equal(ComponentRoles.Endpoint, role.Role);
            Assert.Equal(expectedDetail, role.Detail);
        }

        [Theory]
        [InlineData("BaseApiController")]
        [InlineData("HelperController")]
        [InlineData("InternalPocoController")]
        [InlineData("UserService")]
        public void Ignores_abstract_excluded_and_non_controller_types(string typeName)
        {
            Assert.Null(ControllerAnalyzer.TryClassify(_compilation.Type(typeName)));
        }
    }
}
