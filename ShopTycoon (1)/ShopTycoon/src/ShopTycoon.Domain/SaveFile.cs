using System.Text.Json;

namespace ShopTycoon.Domain;

// Прогресс хранится в одном JSON-файле: операции, остатки, правила, параметры адаптации.
// Сброс игры = удалить файл (или кнопка «Новая игра»), сброс адаптации = GameEngine.ResetAdaptation().
public static class SaveFile
{
    static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    public static void Save(GameData data, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(data, Options));
        File.Move(tmp, path, overwrite: true);   // атомарная замена: сохранение не бьётся при падении
    }

    public static GameData? Load(string path) =>
        File.Exists(path) ? JsonSerializer.Deserialize<GameData>(File.ReadAllText(path), Options) : null;
}
