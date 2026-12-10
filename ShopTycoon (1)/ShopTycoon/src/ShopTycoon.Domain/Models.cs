using System.Text.Json.Serialization;

namespace ShopTycoon.Domain;

public enum Stage { Kiosk = 1, Shop = 2, Chain = 3 }
public enum OpType { Purchase, Sale, Expense, Withdrawal, Expansion, Rejected }
public enum OpSource { Player, Customer, Automation, System }

public class GameState
{
    public int Id { get; set; } = 1;
    public int Day { get; set; } = 1;
    public Stage Stage { get; set; } = Stage.Kiosk;
    public decimal OwnerWallet { get; set; }   // деньги владельца — отдельно от касс магазинов
    public int Seed { get; set; } = 42;        // детерминированная симуляция: тот же seed → те же покупатели
    public long LastOperationId { get; set; }
}

public class Product
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Emoji { get; set; } = "📦";
    public decimal SupplierPrice { get; set; }
    public decimal ReferencePrice { get; set; } // «рыночная» цена, от неё считается реакция на цену
    public double BaseDemand { get; set; }      // штук в день в ларьке при рыночной цене
    public double Elasticity { get; set; } = 1.5;
    public Stage UnlockStage { get; set; } = Stage.Kiosk;
}

public class Store
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public decimal InitialCash { get; set; }
    public decimal Cash { get; set; }
    public int Capacity { get; set; }
    public double Traffic { get; set; } = 1.0;
    public decimal DailyRent { get; set; }
    public decimal DailySalary { get; set; }
    public List<StockItem> Stock { get; set; } = new();
    [JsonIgnore] public int TotalUnits => Stock.Sum(s => s.Quantity);
}

public class StockItem
{
    public int Id { get; set; }
    public int StoreId { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; }
    public decimal SalePrice { get; set; }
}

public class Operation
{
    public long Id { get; set; }
    public int Day { get; set; }
    public int StoreId { get; set; }
    public OpType Type { get; set; }
    public OpSource Source { get; set; }
    public int? RuleId { get; set; }
    public string Description { get; set; } = "";
    public decimal CashBefore { get; set; }
    public decimal CashDelta { get; set; }   // + в кассу, − из кассы
    public decimal CashAfter { get; set; }
    public decimal OwnerDelta { get; set; }  // ненулевой только у изъятий
    public List<OperationLine> Lines { get; set; } = new();
}

public class OperationLine
{
    public long Id { get; set; }
    public long OperationId { get; set; }
    public int ProductId { get; set; }
    public int Quantity { get; set; }        // + поступило, − ушло
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
    public int StockBefore { get; set; }
    public int StockAfter { get; set; }
}

public class AutomationRule
{
    public int Id { get; set; }
    public int StoreId { get; set; }
    public int ProductId { get; set; }
    public int Threshold { get; set; }       // если остаток ≤ порога в конце дня
    public int OrderQuantity { get; set; }   // ...заказать столько
    public bool Enabled { get; set; } = true;
    public int TimesFired { get; set; }
    public int TimesFailed { get; set; }
}

// Адаптивный параметр: интерес покупателей к товару в конкретном магазине.
public class DemandParam
{
    public int Id { get; set; }
    public int StoreId { get; set; }
    public int ProductId { get; set; }
    public double Interest { get; set; } = 1.0;
}

public class DailyStat
{
    public long Id { get; set; }
    public int Day { get; set; }
    public int StoreId { get; set; }
    public int ProductId { get; set; }
    public int Desired { get; set; }   // сколько хотели купить
    public int Sold { get; set; }      // сколько реально продали
    public decimal Price { get; set; }
}

public class AdaptationLog
{
    public long Id { get; set; }
    public int Day { get; set; }
    public int StoreId { get; set; }
    public int? ProductId { get; set; }
    public double Old { get; set; }
    public double New { get; set; }
    public string Reason { get; set; } = "";
}

public class GameData
{
    public GameState State { get; set; } = new();
    public List<Product> Products { get; set; } = new();
    public List<Store> Stores { get; set; } = new();
    public List<Operation> Operations { get; set; } = new();
    public List<AutomationRule> Rules { get; set; } = new();
    public List<DemandParam> Demand { get; set; } = new();
    public List<DailyStat> Stats { get; set; } = new();
    public List<AdaptationLog> Adaptations { get; set; } = new();
}
