namespace ShopTycoon.Domain;

public record OpResult(bool Ok, string Message, Operation Op);
public record Reconciliation(decimal Initial, decimal Sales, decimal Purchases, decimal Expenses,
    decimal Withdrawals, decimal Expansion, decimal Expected, decimal Actual)
{
    public bool Matches => Expected == Actual;
}
public record PeriodReport(decimal Revenue, decimal Purchases, decimal Expenses, decimal Result,
    decimal Investments, decimal Withdrawn);

public class GameEngine(GameData d)
{
    public const decimal ShopUpgradeCost = 25_000m;
    public const int ShopUpgradeMinDay = 7;
    public const decimal NewStoreCost = 120_000m, NewStoreStartCash = 20_000m;
    public const int MaxStores = 5;
    public const double MinInterest = 0.3, MaxInterest = 2.0;
    public const int AdaptWindowDays = 7;

    // ---------- вспомогательное ----------
    Product P(int id) => d.Products.First(p => p.Id == id);

    public StockItem Item(Store s, int productId)
    {
        var it = s.Stock.FirstOrDefault(x => x.ProductId == productId);
        if (it is null)
        {
            it = new StockItem { StoreId = s.Id, ProductId = productId, SalePrice = P(productId).ReferencePrice };
            s.Stock.Add(it);
        }
        return it;
    }

    public DemandParam Param(Store s, int productId)
    {
        var prm = d.Demand.FirstOrDefault(x => x.StoreId == s.Id && x.ProductId == productId);
        if (prm is null) { prm = new DemandParam { StoreId = s.Id, ProductId = productId }; d.Demand.Add(prm); }
        return prm;
    }

    Operation NewOp(Store s, OpType t, OpSource src, string desc, int? ruleId = null) =>
        new() { Day = d.State.Day, StoreId = s.Id, Type = t, Source = src, Description = desc, RuleId = ruleId, CashBefore = s.Cash };

    OpResult Commit(Store s, Operation op)
    {
        op.Id = ++d.State.LastOperationId;
        op.CashAfter = s.Cash;
        op.CashDelta = op.CashAfter - op.CashBefore;
        d.Operations.Add(op);
        return new(op.Type != OpType.Rejected, op.Description, op);
    }

    // Отказ тоже пишется в журнал: игрок видит, что и почему не произошло. Деньги и остатки не меняются.
    OpResult Reject(Store s, OpSource src, string reason, int? ruleId = null) =>
        Commit(s, NewOp(s, OpType.Rejected, src, reason, ruleId));

    OperationLine Move(StockItem it, int delta, decimal unitPrice)
    {
        var l = new OperationLine { ProductId = it.ProductId, Quantity = delta, UnitPrice = unitPrice,
            Amount = Math.Abs(delta) * unitPrice, StockBefore = it.Quantity };
        it.Quantity += delta;
        l.StockAfter = it.Quantity;
        return l;
    }

    // ---------- действия игрока ----------
    public OpResult Purchase(Store s, int productId, int qty, OpSource src = OpSource.Player, int? ruleId = null)
    {
        var p = P(productId);
        if (qty <= 0) return Reject(s, src, "Количество должно быть больше нуля", ruleId);
        if (p.UnlockStage > d.State.Stage) return Reject(s, src, $"«{p.Name}» станет доступен на этапе {p.UnlockStage}", ruleId);
        if (s.TotalUnits + qty > s.Capacity)
            return Reject(s, src, $"Нет места на складе: занято {s.TotalUnits}/{s.Capacity}, поставка {qty} шт.", ruleId);
        var cost = qty * p.SupplierPrice;
        if (s.Cash < cost)
            return Reject(s, src, $"Не хватает денег на «{p.Name}» ×{qty}: нужно {cost:N0} ₽, в кассе {s.Cash:N0} ₽. Поставка не принята.", ruleId);

        var op = NewOp(s, OpType.Purchase, src, $"Поставка «{p.Name}» ×{qty}", ruleId);
        op.Lines.Add(Move(Item(s, productId), +qty, p.SupplierPrice));
        s.Cash -= cost;
        return Commit(s, op);
    }

    public OpResult Sell(Store s, IReadOnlyList<(int ProductId, int Qty)> basket, OpSource src = OpSource.Customer)
    {
        foreach (var (pid, q) in basket)
            if (q <= 0 || Item(s, pid).Quantity < q)
                return Reject(s, src, $"Нельзя продать «{P(pid).Name}» ×{q}: на складе {Item(s, pid).Quantity}");

        var op = NewOp(s, OpType.Sale, src, "Продажа: " + string.Join(", ", basket.Select(b => $"{P(b.ProductId).Name} ×{b.Qty}")));
        foreach (var (pid, q) in basket)
        {
            var it = Item(s, pid);
            var line = Move(it, -q, it.SalePrice);
            op.Lines.Add(line);
            s.Cash += line.Amount;
        }
        return Commit(s, op);
    }

    public void SetPrice(Store s, int productId, decimal price) => Item(s, productId).SalePrice = Math.Max(1, price);

    public OpResult Withdraw(Store s, decimal amount)
    {
        if (amount <= 0 || amount > s.Cash)
            return Reject(s, OpSource.Player, $"Забрать можно от 1 до {Math.Max(0, s.Cash):N0} ₽");
        var op = NewOp(s, OpType.Withdrawal, OpSource.Player, $"Владелец забрал {amount:N0} ₽");
        s.Cash -= amount;
        d.State.OwnerWallet += amount;
        op.OwnerDelta = amount;
        return Commit(s, op);
    }

    // ---------- развитие ----------
    public (bool Can, string Why) CanExpand()
    {
        var main = d.Stores[0];
        return d.State.Stage switch
        {
            Stage.Kiosk => (d.State.Day >= ShopUpgradeMinDay && main.Cash >= ShopUpgradeCost,
                $"Магазин: день ≥ {ShopUpgradeMinDay} (сейчас {d.State.Day}) и {ShopUpgradeCost:N0} ₽ в кассе (сейчас {main.Cash:N0} ₽)"),
            _ => (d.Stores.Count < MaxStores && d.Stores.Any(s => s.Cash >= NewStoreCost),
                $"Новая точка: {NewStoreCost:N0} ₽ в кассе любого магазина, точек {d.Stores.Count}/{MaxStores}")
        };
    }

    public OpResult Expand(Store payer)
    {
        var (can, why) = CanExpand();
        if (!can) return Reject(payer, OpSource.Player, "Расширение недоступно. " + why);

        if (d.State.Stage == Stage.Kiosk)
        {
            var op = NewOp(payer, OpType.Expansion, OpSource.Player, "Ларёк перестроен в магазин: склад 1000, поток ×2.5, новые товары");
            payer.Cash -= ShopUpgradeCost;
            payer.Name = "Магазин №1"; payer.Capacity = 1000; payer.Traffic = 2.5;
            payer.DailyRent = 1500; payer.DailySalary = 2000;
            d.State.Stage = Stage.Shop;
            return Commit(payer, op);
        }

        if (payer.Cash < NewStoreCost) return Reject(payer, OpSource.Player, $"В кассе нет {NewStoreCost:N0} ₽");
        var store = new Store { Id = d.Stores.Max(s => s.Id) + 1, Name = $"Магазин №{d.Stores.Count + 1}",
            Capacity = 800, Traffic = 2.0, DailyRent = 1500, DailySalary = 2000 };
        d.Stores.Add(store);
        var pay = NewOp(payer, OpType.Expansion, OpSource.Player,
            $"Открытие «{store.Name}»: {NewStoreCost - NewStoreStartCash:N0} ₽ ремонт + {NewStoreStartCash:N0} ₽ стартовая касса");
        payer.Cash -= NewStoreCost;
        var res = Commit(payer, pay);
        var recv = NewOp(store, OpType.Expansion, OpSource.System, $"Стартовая касса от «{payer.Name}»");
        store.Cash += NewStoreStartCash;
        Commit(store, recv);
        d.State.Stage = Stage.Chain;
        return res;
    }

    // ---------- симуляция ----------
    public double ExpectedDemand(Store s, Product p)
    {
        var price = Math.Max(Item(s, p.Id).SalePrice, 0.01m);
        var priceFactor = Math.Min(Math.Pow((double)(p.ReferencePrice / price), p.Elasticity), 3.0);
        var weekend = d.State.Day % 7 is 6 or 0 ? 1.3 : 1.0;
        return p.BaseDemand * s.Traffic * Param(s, p.Id).Interest * priceFactor * weekend;
    }

    public void SimulateDays(int days) { for (var i = 0; i < days; i++) SimulateDay(); }

    public void SimulateDay()
    {
        var rng = new Random(d.State.Seed * 10_007 + d.State.Day);
        var active = d.Products.Where(p => p.UnlockStage <= d.State.Stage).ToList();

        foreach (var s in d.Stores.ToList())
        {
            var wanted = new List<int>();
            foreach (var p in active)
                wanted.AddRange(Enumerable.Repeat(p.Id, Poisson(rng, ExpectedDemand(s, p))));

            var queue = wanted.OrderBy(_ => rng.Next()).ToList();
            var sold = new Dictionary<int, int>();
            for (var i = 0; i < queue.Count;)
            {
                var size = Math.Min(rng.Next(1, 4), queue.Count - i);   // корзина покупателя: 1–3 позиции
                var basket = queue.Skip(i).Take(size).GroupBy(x => x)
                    .Select(g => (ProductId: g.Key, Qty: Math.Min(g.Count(), Item(s, g.Key).Quantity)))
                    .Where(b => b.Qty > 0).ToList();
                i += size;
                if (basket.Count == 0) continue;                         // ушёл без покупки
                Sell(s, basket);
                foreach (var b in basket) sold[b.ProductId] = sold.GetValueOrDefault(b.ProductId) + b.Qty;
            }

            foreach (var p in active)
                d.Stats.Add(new DailyStat { Day = d.State.Day, StoreId = s.Id, ProductId = p.Id,
                    Desired = wanted.Count(x => x == p.Id), Sold = sold.GetValueOrDefault(p.Id), Price = Item(s, p.Id).SalePrice });

            PayExpenses(s);
            RunAutomation(s);
            Adapt(s);
        }
        d.State.Day++;
    }

    void PayExpenses(Store s)
    {
        var total = s.DailyRent + s.DailySalary;
        if (total == 0) return;
        var op = NewOp(s, OpType.Expense, OpSource.System, $"Аренда {s.DailyRent:N0} ₽ + зарплата {s.DailySalary:N0} ₽");
        s.Cash -= total;   // обязательный платёж: касса может уйти в минус, тогда закупки и изъятия блокируются
        Commit(s, op);
    }

    void RunAutomation(Store s)
    {
        foreach (var rule in d.Rules.Where(r => r.Enabled && r.StoreId == s.Id))
        {
            if (Item(s, rule.ProductId).Quantity > rule.Threshold) continue;
            var res = Purchase(s, rule.ProductId, rule.OrderQuantity, OpSource.Automation, rule.Id);
            if (res.Ok) rule.TimesFired++; else rule.TimesFailed++;
        }
    }

    // ---------- адаптация спроса ----------
    void Adapt(Store s)
    {
        var from = d.State.Day - AdaptWindowDays + 1;
        foreach (var g in d.Stats.Where(x => x.StoreId == s.Id && x.Day >= from).GroupBy(x => x.ProductId))
        {
            int desired = g.Sum(x => x.Desired), sold = g.Sum(x => x.Sold);
            if (desired < 5) continue;   // мало данных — не делаем выводов
            var p = P(g.Key);
            var lost = 1 - (double)sold / desired;
            var avgPrice = g.Average(x => x.Price);

            double k; string why;
            if (lost > 0.2) { k = 0.95; why = $"за {AdaptWindowDays} дн. {lost:P0} желающих не нашли товар"; }
            else if (avgPrice > p.ReferencePrice * 1.3m) { k = 0.97; why = $"средняя цена {avgPrice:N0} ₽ выше рыночной {p.ReferencePrice:N0} ₽ на 30%+"; }
            else if (lost < 0.05 && avgPrice <= p.ReferencePrice) { k = 1.03; why = "товар стабильно есть по честной цене"; }
            else continue;

            var prm = Param(s, g.Key);
            var old = prm.Interest;
            prm.Interest = Math.Clamp(old * k, MinInterest, MaxInterest);
            if (Math.Abs(prm.Interest - old) > 1e-9)
                d.Adaptations.Add(new AdaptationLog { Day = d.State.Day, StoreId = s.Id, ProductId = g.Key,
                    Old = old, New = prm.Interest, Reason = why });
        }
    }

    public void ResetAdaptation()
    {
        foreach (var prm in d.Demand) prm.Interest = 1.0;
        d.Adaptations.Add(new AdaptationLog { Day = d.State.Day, StoreId = 0, Reason = "Сброс адаптации: интерес всех товаров = 1.0" });
    }

    // ---------- отчёты ----------
    public Reconciliation Reconcile(Store s)
    {
        var ops = d.Operations.Where(o => o.StoreId == s.Id && o.Type != OpType.Rejected).ToList();
        decimal Sum(OpType t) => ops.Where(o => o.Type == t).Sum(o => o.CashDelta);
        return new(s.InitialCash, Sum(OpType.Sale), Sum(OpType.Purchase), Sum(OpType.Expense),
            Sum(OpType.Withdrawal), Sum(OpType.Expansion), s.InitialCash + ops.Sum(o => o.CashDelta), s.Cash);
    }

    // Результат периода = выручка − закупки − аренда и зарплата (кассовый метод).
    // Инвестиции в расширение и изъятия владельца показаны отдельно и в результат не входят.
    public PeriodReport Report(int fromDay, int toDay, int? storeId = null)
    {
        var ops = d.Operations.Where(o => o.Type != OpType.Rejected && o.Day >= fromDay && o.Day <= toDay
                                          && (storeId == null || o.StoreId == storeId)).ToList();
        decimal Sum(OpType t) => ops.Where(o => o.Type == t).Sum(o => o.CashDelta);
        decimal rev = Sum(OpType.Sale), pur = -Sum(OpType.Purchase), exp = -Sum(OpType.Expense);
        var inv = -ops.Where(o => o.Type == OpType.Expansion && o.CashDelta < 0).Sum(o => o.CashDelta);
        return new(rev, pur, exp, rev - pur - exp, inv, -Sum(OpType.Withdrawal));
    }

    static int Poisson(Random r, double lambda)
    {
        if (lambda <= 0) return 0;
        if (lambda > 30)
        {
            var gauss = Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());
            return Math.Max(0, (int)Math.Round(lambda + Math.Sqrt(lambda) * gauss));
        }
        double limit = Math.Exp(-lambda), prod = 1; var k = 0;
        do { k++; prod *= r.NextDouble(); } while (prod > limit);
        return k - 1;
    }
}
