using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Facturation.App.Views.Replica;
using Facturation.App.Views.Replica.Forms;
using Facturation.App.Views.Replica.Screens;
using Xunit;

namespace Facturation.Tests.App;

/// <summary>The client form: short for a person, complete for a business.</summary>
public class ClientFormTests
{
    private static readonly string[] BusinessOnly = { "Code", "Category", "Activity", "Mobile", "Email", "Register", "Tax", "TaxArticle", "Statistics", "Partner" };

    [Fact]
    public void A_new_client_is_a_person_and_the_business_fields_appear_on_demand() => OnScreenThread(() =>
    {
        var form = FormOf(new ShopParty("Amina", 0m) { Code = "CL007" });

        Assert.All(BusinessOnly, key => Assert.False(IsShown(form, key), key));
        Assert.All(new[] { "Name", "Phone", "Address", "City", "Limit", "Opening" }, key => Assert.True(IsShown(form, key), key));
        Assert.Null(form.FindProblem());
        Assert.Equal("CL007", form.Values.Text("Code"));

        form.SetText("Code", string.Empty);
        Assert.Null(form.FindProblem());
        Choose(form, "Form.Type.1");
        Assert.All(BusinessOnly, key => Assert.True(IsShown(form, key), key));
        Assert.NotNull(form.FindProblem());

        form.SetText("Tax", "123");
        Choose(form, "Form.Type.0");
        Assert.False(IsShown(form, "Tax"));
        Assert.Equal("123", form.Values.Text("Tax"));
    });

    [Fact]
    public void No_two_shown_fields_stand_in_the_same_place() => OnScreenThread(() =>
    {
        var form = FormOf(new ShopParty("Amina", 0m) { Code = "CL007" });
        foreach (var type in new[] { "Form.Type.1", "Form.Type.0" })
        {
            Choose(form, type);
            var places = form.Children.Cast<UIElement>().Where(c => c.Visibility == Visibility.Visible).Select(c => (Grid.GetRow(c), Grid.GetColumn(c))).ToList();
            Assert.Equal(places.Count, places.Distinct().Count());
            Assert.Equal(places.Max(p => p.Item1) + 1, places.Select(p => p.Item1).Distinct().Count());
        }
    });

    [Fact]
    public void A_client_with_business_details_opens_as_a_business() => OnScreenThread(() =>
    {
        Assert.True(IsShown(FormOf(new ShopParty("Sarl", 0m) { TaxNumber = "1" }), "Tax"));
        Assert.True(IsShown(FormOf(new ShopParty("Gros", 0m) { Category = "Grossiste" }), "Category"));
        Assert.True(IsShown(FormOf(new ShopParty("Reel", 0m) { IsFlatRate = false }), "Tax"));
    });

    [Fact]
    public void A_person_still_sees_a_mobile_number_that_was_saved_before() => OnScreenThread(() =>
    {
        var form = FormOf(new ShopParty("Amina", 0m) { Mobile = "0550" });

        Assert.True(IsShown(form, "Mobile"));
        Assert.False(IsShown(form, "Tax"));
    });

    private static FormPanel FormOf(ShopParty client) => new(PartyLists.ClientFields(client, new[] { "Aucun" }), 3);

    private static bool IsShown(FormPanel form, string key) =>
        form.Children.Cast<FrameworkElement>().Single(cell => Find(cell, "Form." + key) != null).Visibility == Visibility.Visible;

    private static void Choose(FormPanel form, string id) => ((RadioButton)Find(form, id)).IsChecked = true;

    private static DependencyObject Find(DependencyObject from, string id) =>
        AutomationProperties.GetAutomationId(from) == id ? from
        : LogicalTreeHelper.GetChildren(from).OfType<DependencyObject>().Select(child => Find(child, id)).FirstOrDefault(found => found != null);

    /// <summary>Runs on a thread that is allowed to build screen elements, and passes any failure on.</summary>
    private static void OnScreenThread(Action test)
    {
        ExceptionDispatchInfo failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                test();
            }
            catch (Exception e)
            {
                failure = ExceptionDispatchInfo.Capture(e);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        failure?.Throw();
    }
}
