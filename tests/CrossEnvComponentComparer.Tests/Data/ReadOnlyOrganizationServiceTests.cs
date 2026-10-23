using System;
using CrossEnvComponentComparer.Core.Data;
using CrossEnvComponentComparer.Tests.Fakes;
using Microsoft.Crm.Sdk.Messages;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Messages;
using Microsoft.Xrm.Sdk.Query;

namespace CrossEnvComponentComparer.Tests.Data
{
    [TestClass]
    public class ReadOnlyOrganizationServiceTests
    {
        private FakeOrganizationService inner;
        private ReadOnlyOrganizationService service;

        [TestInitialize]
        public void Setup()
        {
            inner = new FakeOrganizationService("Dev");
            service = new ReadOnlyOrganizationService(inner);
        }

        [TestMethod]
        public void Create_Update_Delete_AreBlocked()
        {
            Assert.ThrowsException<ReadOnlyViolationException>(() => service.Create(new Entity("account")));
            Assert.ThrowsException<ReadOnlyViolationException>(() => service.Update(new Entity("account", Guid.NewGuid())));
            Assert.ThrowsException<ReadOnlyViolationException>(() => service.Delete("account", Guid.NewGuid()));
            Assert.ThrowsException<ReadOnlyViolationException>(() =>
                service.Associate("account", Guid.NewGuid(), new Relationship("x"), new EntityReferenceCollection()));
            Assert.ThrowsException<ReadOnlyViolationException>(() =>
                service.Disassociate("account", Guid.NewGuid(), new Relationship("x"), new EntityReferenceCollection()));
            Assert.AreEqual(0, inner.CallCount, "No call may reach the real service.");
        }

        [TestMethod]
        public void WriteMessagesThroughExecute_AreBlocked()
        {
            Assert.ThrowsException<ReadOnlyViolationException>(() => service.Execute(new CreateRequest { Target = new Entity("account") }));
            Assert.ThrowsException<ReadOnlyViolationException>(() => service.Execute(new PublishAllXmlRequest()));
            Assert.ThrowsException<ReadOnlyViolationException>(() => service.Execute(new ExecuteMultipleRequest()));
            Assert.ThrowsException<ReadOnlyViolationException>(() => service.Execute(new OrganizationRequest("ImportSolution")));
            Assert.AreEqual(0, inner.CallCount);
        }

        [TestMethod]
        public void ReadMessages_AreForwarded()
        {
            service.RetrieveMultiple(new QueryExpression("systemform"));
            service.Execute(new WhoAmIRequest());
            service.Execute(new RetrieveMultipleRequest { Query = new QueryExpression("savedquery") });
            Assert.AreEqual(3, inner.CallCount);
        }
    }
}
