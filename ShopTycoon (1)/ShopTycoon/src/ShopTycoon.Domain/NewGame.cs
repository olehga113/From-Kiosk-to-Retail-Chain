namespace ShopTycoon.Domain;

public static class NewGame
{
    public const decimal StartCash = 15_000m;

    public static GameData Create(int seed = 42)
    {
        Product P(int id, string n, string e, decimal cost, decimal price, double demand, Stage st = Stage.Kiosk) =>
            new() { Id = id, Name = n, Emoji = e, SupplierPrice = cost, ReferencePrice = price, BaseDemand = demand, UnlockStage = st };

        var data = new GameData
        {
            State = new GameState { Seed = seed },
            Products =
            {
                P(1, "Вода", "💧", 25, 50, 12), P(2, "Кофе", "☕", 30, 90, 10),
                P(3, "Шоколадка", "🍫", 40, 80, 8), P(4, "Чипсы", "🥔", 60, 110, 7),
                P(5, "Жвачка", "🍬", 20, 45, 6), P(6, "Газета", "📰", 25, 50, 3),
                P(7, "Хлеб", "🍞", 30, 55, 15, Stage.Shop), P(8, "Молоко", "🥛", 55, 90, 12, Stage.Shop),
                P(9, "Яйца", "🥚", 70, 120, 8, Stage.Shop), P(10, "Сыр", "🧀", 250, 400, 5, Stage.Shop),
                P(11, "Фрукты", "🍎", 60, 110, 10, Stage.Shop), P(12, "Бытовая химия", "🧴", 120, 220, 4, Stage.Shop),
            },
            Stores = { new Store { Id = 1, Name = "Ларёк", InitialCash = StartCash, Cash = StartCash,
                                   Capacity = 200, Traffic = 1.0, DailyRent = 300 } }
        };
        return data;
    }
}
