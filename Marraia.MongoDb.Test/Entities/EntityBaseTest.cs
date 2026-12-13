using Bogus;
using FluentAssertions;
using Marraia.MongoDb.Test.Comum.Entities;
using System;
using Xunit;

namespace Marraia.MongoDb.Test.Entities
{
    public class EntityBaseTest
    {
        [Fact]
        public void ShouldEqualsTrueObject()
        {
            //arrange
            var faker = new Faker("pt_BR");
            var id = Guid.NewGuid();
            var name = faker.Person.FirstName;
            var surname = faker.Person.LastName;
            var obj1 = new PersonTest(id) { Name = name, Surname = surname };
            var obj2 = new PersonTest(id) { Name = name, Surname = surname };

            //act
            var equals = obj1.Equals(obj2);

            //assert
            equals
                .Should()
                .BeTrue();
        }

        [Fact]
        public void ShouldEqualsFalseObject()
        {
            //arrange
            var faker = new Faker("pt_BR");
            var name = faker.Person.FirstName;
            var surname = faker.Person.LastName;
            var obj1 = new PersonTest() { Name = name, Surname = surname };
            var obj2 = new PersonTest() { Name = name, Surname = surname };

            //act
            var equals = obj1.Equals(obj2);

            //assert
            equals
                .Should()
                .BeFalse();
        }


        [Fact]
        public void ShouldOperatorGetHashCodeObject()
        {
            //arrange
            var id = Guid.NewGuid();
            var faker = new Faker("pt_BR");
            var name = faker.Person.FirstName;
            var surname = faker.Person.LastName;
            var obj1 = new PersonTest(id) { Name = name, Surname = surname };
            var preview = obj1.GetType().GetHashCode() * 907 + id.GetHashCode();

            //act
            var hashCode = obj1.GetHashCode();

            //assert
            hashCode
                .Should()
                .Be(preview);
        }

        private sealed class AnimalTest : Marraia.MongoDb.Core.Entity<Guid>
        {
            public AnimalTest(Guid id) { Id = id; }
        }

        private sealed class TagTest : Marraia.MongoDb.Core.Entity<string>
        {
            public TagTest(string id) { Id = id; }
        }

        [Fact]
        public void EntidadesDeTiposDiferentesComMesmoIdNaoSaoIguais()
        {
            var id = Guid.NewGuid();

            new PersonTest(id).Equals(new AnimalTest(id)).Should().BeFalse();
        }

        [Fact]
        public void EntidadesNovasSemIdSoSaoIguaisAElasMesmas()
        {
            var a = new PersonTest(Guid.Empty);
            var b = new PersonTest(Guid.Empty);

            (a == b).Should().BeFalse();
            a.Equals(a).Should().BeTrue();
            a.GetHashCode().Should().Be(a.GetHashCode());
        }

        [Fact]
        public void EntidadeComIdStringComparaPeloValor()
        {
            (new TagTest("x") == new TagTest("x")).Should().BeTrue();
            (new TagTest("x") == new TagTest("y")).Should().BeFalse();
            (new TagTest("") == new TagTest("")).Should().BeFalse("Id vazio é entidade nova");
            (new TagTest(null!) == new TagTest(null!)).Should().BeFalse("Id null é entidade nova");
        }
    }
}
