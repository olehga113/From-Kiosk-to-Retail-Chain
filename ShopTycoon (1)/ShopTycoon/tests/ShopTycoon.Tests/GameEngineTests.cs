using ShopTycoon.Domain;

namespace ShopTycoon.Tests;

public class GameEngineTests
{
    const int Water = 1, Coffee = 2;
    static (GameData d, GameEngine e, Store s) NewGameSetup()
    {
        var d = NewGame.Create(seed: 7);
        return (d, new GameEngine(d), d.Stores[0]);
    }

    [Fact]
    public void Purchase_IncreasesStock_DecreasesCash()
    {
        var (_, e, s) = NewGameSetup();
        var r = e.Purchase(s, Water, 40);   // 40 × 25 ₽
        Assert.True(r.Ok);
        Assert.Equal(40, e.Item(s, Water).Quantity);
        Assert.Equal(15_000m - 1_000m, s.Cash);
        Assert.Equal(-1_000m, r.Op.CashDelta);
        Assert.Equal(0, r.Op.Lines[0].StockBefore);
        Assert.Equal(40, r.Op.Lines[0].StockAfter);
    }

    [Fact]
    public void Sale_DecreasesStock_IncreasesCash()
    {
        var (_, e, s) = NewGameSetup();
        e.Purchase(s, Water, 10);
        var cash = s.Cash;
        var r = e.Sell(s, new[] { (Water, 3) });
        Assert.True(r.Ok);
        Assert.Equal(7, e.Item(s, Water).Quantity);
        Assert.Equal(cash + 3 * 50m, s.Cash);
    }

    [Fact]
    public void CannotSell_MoreThanInStock_NothingChanges()
    {
        var (d, e, s) = NewGameSetup();
        e.Purchase(s, Water, 2);
        var cash = s.Cash;
        var r = e.Sell(s, new[] { (Water, 5) });
        Assert.False(r.Ok);
        Assert.Equal(OpType.Rejected, d.Operations.Last().Type);
        Assert.Equal(2, e.Item(s, Water).Quantity);
        Assert.Equal(cash, s.Cash);
    }

    [Fact]
    public void Purchase_WithoutMoney_IsRejected_AndLogged()
    {
        var (d, e, s) = NewGameSetup();
        var r = e.Purchase(s, Coffee, 190);   // 5 700 ₽ — хватает
        Assert.True(r.Ok);
        s.Cash = 100;
        var rejected = e.Purchase(s, Coffee, 5);
        Assert.False(rejected.Ok);
        Assert.Contains("Не хватает денег", rejected.Message);
        Assert.Equal(190, e.Item(s, Coffee).Quantity);
        Assert.Equal(100m, s.Cash);
        Assert.Equal(0m, d.Operations.Last().CashDelta);
    }

    [Fact]
    public void Withdrawal_GoesToOwner_AndIsNotPartOfResult()
    {
        var (d, e, s) = NewGameSetup();
        e.Purchase(s, Water, 100);
        e.SimulateDays(5);
        var before = e.Report(1, 100);
        e.Withdraw(s, 2_000);
        var after = e.Report(1, 100);
        Assert.Equal(2_000m, d.State.OwnerWallet);
        Assert.Equal(before.Result, after.Result);
        Assert.Equal(2_000m, after.Withdrawn);
    }

    [Fact]
    public void BulkSimulation_WithAutomation_TotalsMatchOperations()
    {
        var (d, e, s) = NewGameSetup();
        e.Purchase(s, Water, 50);
        e.Purchase(s, Coffee, 50);
        d.Rules.Add(new AutomationRule { Id = 1, StoreId = s.Id, ProductId = Water, Threshold = 10, OrderQuantity = 40 });

        e.SimulateDays(60);

        Assert.True(d.Operations.Count(o => o.Type == OpType.Sale) > 300);
        Assert.Contains(d.Operations, o => o.Source == OpSource.Automation && o.RuleId == 1);
        foreach (var store in d.Stores)
            Assert.True(e.Reconcile(store).Matches);
        Assert.All(d.Stores.SelectMany(x => x.Stock), it => Assert.True(it.Quantity >= 0));
    }

    [Fact]
    public void Adaptation_HighPrice_LowersInterest_PastOperationsUntouched_Reset()
    {
        var (d, e, s) = NewGameSetup();
        e.Purchase(s, Water, 150);
        e.SetPrice(s, Water, 100);           // вдвое выше рынка
        e.SimulateDays(7);
        var snapshot = d.Operations.Select(o => (o.Id, o.CashDelta)).ToList();

        e.SimulateDays(7);

        Assert.True(e.Param(s, Water).Interest < 1.0);
        Assert.Contains(d.Adaptations, a => a.ProductId == Water && a.New < a.Old);
        Assert.Equal(snapshot, d.Operations.Take(snapshot.Count).Select(o => (o.Id, o.CashDelta)).ToList());

        e.ResetAdaptation();
        Assert.All(d.Demand, p => Assert.Equal(1.0, p.Interest));
    }

    [Fact]
    public void SameSeed_GivesSameResult()
    {
        decimal Run() { var (_, e, s) = NewGameSetup(); e.Purchase(s, Water, 100); e.SimulateDays(20); return s.Cash; }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void SaveAndLoad_RestoresProgress()
    {
        var (d, e, s) = NewGameSetup();
        e.Purchase(s, Water, 100);
        e.SimulateDays(10);
        var path = Path.Combine(Path.GetTempPath(), $"shop-{Guid.NewGuid()}.json");

        SaveFile.Save(d, path);
        var loaded = SaveFile.Load(path)!;
        File.Delete(path);

        Assert.Equal(d.State.Day, loaded.State.Day);
        Assert.Equal(s.Cash, loaded.Stores[0].Cash);
        Assert.Equal(d.Operations.Count, loaded.Operations.Count);
        Assert.True(new GameEngine(loaded).Reconcile(loaded.Stores[0]).Matches);
    }
}
