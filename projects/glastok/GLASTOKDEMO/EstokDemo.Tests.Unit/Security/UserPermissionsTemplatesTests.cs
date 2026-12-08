using EstokDemo.Shared;
using FluentAssertions;
using Xunit;

namespace EstokDemo.Tests.Unit.Security;

/// <summary>
/// Batch 6 fix#1 (BUSINESS DECISION) — junior Sales rol şablonu, oluşturduğu siparişi
/// iptal edebilmeli (CanCancelSalesOrders) ki kendi taslağının kilitlediği stoğu serbest
/// bırakabilsin. CanConfirmSalesOrders bilinçli olarak verilmez (görev ayrılığı).
/// </summary>
public class UserPermissionsTemplatesTests
{
    [Fact]
    public void SalesTeam_CanCreateAndCancel_ButNotConfirm()
    {
        var p = UserPermissionsTemplates.SalesTeam();

        p.CanCreateSalesOrders.Should().BeTrue();
        p.CanCancelSalesOrders.Should().BeTrue("satışçı kendi taslağını iptal edip stoğu serbest bırakabilmeli");
        p.CanConfirmSalesOrders.Should().BeFalse("onay görev ayrılığı gereği SeniorSales/Admin'de kalır");
    }

    [Fact]
    public void SeniorSalesTeam_CanCancel_Unchanged()
    {
        UserPermissionsTemplates.SeniorSalesTeam().CanCancelSalesOrders.Should().BeTrue();
    }

    [Fact]
    public void SeniorSalesTeam_CanConfirmOrders_InBothTemplateSources()
    {
        // GÜV-04: SalesTeam notu "onay SeniorSales/Admin'de kalır" diyor ama şablon onay vermiyordu.
        UserPermissionsTemplates.SeniorSalesTeam().CanConfirmSalesOrders.Should().BeTrue();
        EstokDemo.Core.Entities.UserPermissions.SeniorSalesTeam().CanConfirmSalesOrders.Should().BeTrue();
    }

    [Theory]
    [InlineData("Warehouse", false)]
    [InlineData("SeniorWarehouse", false)]
    [InlineData("Sales", true)]
    [InlineData("SeniorSales", true)]
    [InlineData("Admin", true)]
    public void SalesOrderPricing_IsHiddenFromWarehouseRoles(string role, bool expected)
    {
        // GÜV-07: depo şablonları fiyatı ezmiyordu; DTO varsayılanı true olduğundan tutarlar görünüyordu.
        UserPermissionsTemplates.ForRole(role).CanViewSalesOrderPricing.Should().Be(expected);
    }

    [Fact]
    public void SalesOrderPricing_DefaultsToDenied()
    {
        new EstokDemo.Shared.DTOs.UserPermissionsDto().CanViewSalesOrderPricing.Should().BeFalse();
    }
}
