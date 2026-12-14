using EgeMania.Models;

namespace EgeMania.Services
{
    // Состояние серии дней: потеряна ли она, что показывать, как возобновить
    public static class StreakInfo
    {
        private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

        // Серия была, но пропущен хотя бы один полный день
        public static bool IsLost(User u) =>
            u.StreakDays > 0 && (u.LastActivityDate == null || u.LastActivityDate < Today.AddDays(-1));

        // Число, которое видит ученик (потерянная серия = 0)
        public static int Current(User u) => IsLost(u) ? 0 : u.StreakDays;

        // Сколько дней серии было потеряно
        public static int LostDays(User u) => IsLost(u) ? u.StreakDays : 0;

        // Заход на страницу (GET): засчитывается раз в сутки, но потерянную серию не трогает,
        // чтобы ученик успел выбрать «Возобновить» или «Начать заново»
        public static async Task<bool> VisitAsync(GameService game, User u)
        {
            if (u.LastActivityDate == Today) return false;
            if (IsLost(u)) return false;
            await game.TouchStreakAsync(u);
            return true;
        }

        // Возобновить: сегодняшний день продолжает старую серию (+1)
        public static async Task<bool> RestoreAsync(GameService game, User u)
        {
            if (!IsLost(u)) return false;
            u.LastActivityDate = Today.AddDays(-1);
            await game.TouchStreakAsync(u);
            return true;
        }

        // Начать заново: серия снова с 1
        public static async Task<bool> RestartAsync(GameService game, User u)
        {
            if (!IsLost(u)) return false;
            u.StreakDays = 0;
            u.LastActivityDate = null;
            await game.TouchStreakAsync(u);
            return true;
        }
    }
}
