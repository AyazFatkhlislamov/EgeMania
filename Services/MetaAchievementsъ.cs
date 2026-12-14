using EgeMania.Data;
using EgeMania.Models;
using Microsoft.EntityFrameworkCore;

namespace EgeMania.Services
{
    // Достижения «по состоянию ученика»: проверяются после любого POST-запроса
    public static class MetaAchievements
    {
        public static async Task<List<string>> CheckAsync(AppDbContext db, GameService game, User user)
        {
            var uid = user.Id;

            var earned = (await db.UserAchievements.AsNoTracking()
                .Where(x => x.UserId == uid)
                .Select(x => x.Achievement.Code)
                .ToListAsync()).ToHashSet();

            var done = await db.UserProgress.AsNoTracking()
                .Where(p => p.UserId == uid && p.IsCompleted)
                .GroupBy(p => p.Node.NodeType)
                .Select(g => new { Type = g.Key, C = g.Count() })
                .ToListAsync();
            int Cnt(string type) => done.Where(d => d.Type == type).Sum(d => d.C);
            var total = done.Sum(d => d.C);

            var books = await db.UserSubjects.AsNoTracking()
                .Where(x => x.UserId == uid)
                .Select(x => x.BossDefeated)
                .ToListAsync();
            var resolved = await db.UserMistakes.CountAsync(m => m.UserId == uid && m.IsResolved);

            var want = new List<string>();
            void Want(string code, bool ok) { if (ok && !earned.Contains(code)) want.Add(code); }

            Want("first_test", Cnt("test") >= 1);
            Want("first_exam", Cnt("exam") >= 1);
            Want("notes_10", Cnt("note") >= 10);
            Want("notes_30", Cnt("note") >= 30);
            Want("nodes_50", total >= 50);

            Want("rank_apprentice", user.Xp >= 500);
            Want("rank_mage", user.Xp >= 2000);
            Want("rank_senior", user.Xp >= 4000);
            Want("rank_supreme", user.Xp >= 7000);

            Want("mistakes_20", resolved >= 20);
            Want("boss_3", books.Count(b => b) >= 3);
            Want("boss_all", books.Count(b => b) >= 11);
            Want("all_books", books.Count >= 11);

            Want("streak_3", StreakInfo.Current(user) >= 3);
            Want("streak_30", StreakInfo.Current(user) >= 30);

            Want("patron", user.IsPremium);
            Want("new_look", !string.IsNullOrWhiteSpace(user.AvatarCode) && user.AvatarCode != "hat");

            if (DateTime.Now.Hour < 5 && !earned.Contains("night_owl"))
                Want("night_owl", await db.UserProgress.AnyAsync(p =>
                    p.UserId == uid && p.IsCompleted && p.CompletedAt >= DateTime.Today));

            var result = new List<string>();
            foreach (var code in want)
            {
                var a = await game.GrantAsync(user, code);
                if (a != null) result.Add($"{a.Title} (+{a.XpReward} XP)");
            }
            if (result.Count > 0) await db.SaveChangesAsync();
            return result;
        }
    }
}
