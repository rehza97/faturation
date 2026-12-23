using System;
using Facturation.Data.Repositories;
using Facturation.Data.Unit;
using Facturation.Tests.Support;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Facturation.Tests.Data;

/// <summary>Real encrypted database. No mocks.</summary>
public class CustomerDatabaseTests
{
    private readonly SecurityHarness _h = new();
    private readonly CustomerRepository _customers = new();

    private CustomerRecord New(string code = "C-0001", string name = "Karim") => new()
    {
        Id = Guid.NewGuid(),
        ShopId = _h.ShopId,
        Code = code,
        Name = name,
        Phone = "0550123456",
        Address = "Alger",
        Notes = "note privée",
        Active = true,
    };

    private void Add(CustomerRecord customer)
    {
        using var unit = new UnitOfWork(_h.Database);
        _customers.Insert(unit, customer, _h.Clock.UtcNow);
        unit.Commit();
    }

    [Fact]
    public void A_customer_round_trips_with_every_field_and_is_found_by_id_and_code_ignoring_case()
    {
        var customer = New();
        Add(customer);

        using var unit = new UnitOfWork(_h.Database, forReadingOnly: true);
        foreach (var found in new[] { _customers.FindById(unit, customer.Id), _customers.FindByCode(unit, _h.ShopId, "c-0001") })
        {
            Assert.Equal(customer.Id, found.Id);
            Assert.Equal("C-0001", found.Code);
            Assert.Equal("Karim", found.Name);
            Assert.Equal("0550123456", found.Phone);
            Assert.Equal("Alger", found.Address);
            Assert.Equal("note privée", found.Notes);
            Assert.True(found.Active);
        }

        Assert.Null(_customers.FindByCode(unit, _h.ShopId, "C-9999"));
        Assert.Null(_customers.FindById(unit, Guid.NewGuid()));
    }

    [Fact]
    public void Optional_fields_may_be_null()
    {
        var customer = New();
        customer.Phone = customer.Address = customer.Notes = null;
        Add(customer);

        using var unit = new UnitOfWork(_h.Database, forReadingOnly: true);
        var found = _customers.FindById(unit, customer.Id);
        Assert.Null(found.Phone);
        Assert.Null(found.Address);
        Assert.Null(found.Notes);
    }

    [Fact]
    public void Update_changes_the_details_but_never_the_code_and_switching_off_keeps_the_row()
    {
        var customer = New();
        Add(customer);

        using (var unit = new UnitOfWork(_h.Database))
        {
            customer.Name = "Karim Benali";
            customer.Code = "SHOULD-NOT-CHANGE";
            customer.Active = false;
            _customers.Update(unit, customer, _h.Clock.UtcNow);
            unit.Commit();
        }

        using var read = new UnitOfWork(_h.Database, forReadingOnly: true);
        var found = _customers.FindById(read, customer.Id);
        Assert.Equal("Karim Benali", found.Name);
        Assert.Equal("C-0001", found.Code);
        Assert.False(found.Active);
        Assert.Single(_customers.Page(read, "", 0, 100, out _));
    }

    [Fact]
    public void The_database_refuses_the_same_code_in_another_letter_case()
    {
        Add(New("C-0001"));
        var ex = Assert.Throws<SqliteException>(() => Add(New("c-0001", "Autre")));
        Assert.Contains("UNIQUE", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, _h.Count("customer"));
    }

    [Fact]
    public void List_is_by_name_ignoring_case()
    {
        Add(New("C-0001", "zineb"));
        Add(New("C-0002", "Amine"));
        Add(New("X", "bachir"));

        using var unit = new UnitOfWork(_h.Database, forReadingOnly: true);
        Assert.Equal(new[] { "Amine", "bachir", "zineb" }, _customers.Page(unit, "", 0, 100, out _).ConvertAll(c => c.Name).ToArray());
    }

    [Fact]
    public void A_rolled_back_insert_leaves_nothing()
    {
        using (var unit = new UnitOfWork(_h.Database))
        {
            _customers.Insert(unit, New(), _h.Clock.UtcNow);
        }

        Assert.Equal(0, _h.Count("customer"));
    }

    [Fact]
    public void Page_searches_name_code_and_phone_ignoring_case_and_accents_and_pages_with_a_total()
    {
        Add(New("C-0001", "Hélène Benali"));
        Add(New("VIP-9", "Karim"));
        for (var i = 0; i < 12; i++)
        {
            Add(New("Z-" + i, "Zz " + i.ToString("D2")));
        }

        using var unit = new UnitOfWork(_h.Database, forReadingOnly: true);
        Assert.Equal("Hélène Benali", Assert.Single(_customers.Page(unit, "HELENE", 0, 100, out _)).Name);
        Assert.Equal("Karim", Assert.Single(_customers.Page(unit, "vip", 0, 100, out _)).Name);
        Assert.Equal(14, _customers.Page(unit, "0550123456", 0, 100, out var phoneTotal).Count); // every test customer has this phone
        Assert.Equal(14, phoneTotal);
        var second = _customers.Page(unit, "", 10, 10, out var total);
        Assert.Equal(14, total);
        Assert.Equal(4, second.Count);
    }
}
