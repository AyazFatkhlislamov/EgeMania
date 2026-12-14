namespace EgeMania.Models
{
    // ---------- Константы ----------
    public static class NodeTypes
    {
        public const string Note = "note";
        public const string Test = "test";
        public const string Exam = "exam";
        public const string Boss = "boss";
    }

    // ---------- Общие правила игры ----------
    public static class GameRules
    {
        public const int TrialPassPercent = 75;      // порог зачёта в Зале испытаний
        public const int BossCooldownMinutes = 5;    // пауза после поражения в бою
        public const string SiteVersion = "1.0.0 Beta";
    }

    // ---------- Подписка Академии (демо, без реальной оплаты) ----------
    public class SubscriptionPlan
    {
        public string Code { get; init; } = "";
        public string Title { get; init; } = "";
        public int Months { get; init; }
        public int DiscountPercent { get; init; }

        public int FullPrice => SubscriptionPlans.MonthlyPrice * Months;
        public int Price => (int)Math.Round(FullPrice * (100 - DiscountPercent) / 100m, MidpointRounding.AwayFromZero);
        public int PerMonth => (int)Math.Round(Price / (decimal)Months, MidpointRounding.AwayFromZero);
        public int Savings => FullPrice - Price;
    }

    public static class SubscriptionPlans
    {
        public const int MonthlyPrice = 490;   // рублей за 1 месяц

        public static readonly SubscriptionPlan[] All =
        {
            new() { Code = "1m", Title = "1 месяц",   Months = 1,  DiscountPercent = 0 },
            new() { Code = "3m", Title = "3 месяца",  Months = 3,  DiscountPercent = 15 },
            new() { Code = "1y", Title = "1 год",     Months = 12, DiscountPercent = 30 }
        };

        public static SubscriptionPlan? Find(string? code) => All.FirstOrDefault(p => p.Code == code);
    }

    // ---------- Тематические аватарки ----------
    public static class Avatars
    {
        public static readonly (string Code, string Title)[] All =
        {
            ("hat",     "Шляпа мага"),
            ("owl",     "Мудрая сова"),
            ("crystal", "Кристалл знаний"),
            ("tome",    "Древний том"),
            ("flask",   "Колба алхимика"),
            ("rune",    "Руна Академии"),
            ("crown",   "Корона наставника"),
            ("wand",    "Волшебная палочка")
        };

        public static bool IsValid(string? code) => All.Any(a => a.Code == code);
    }

    public static class Ranks
    {
        private static readonly (int Xp, string Title)[] Table =
        {
            (0,    "Ученик-послушник"),
            (500,  "Подмастерье"),
            (2000, "Маг"),
            (4000, "Старший маг"),
            (7000, "Верховный маг")
        };

        public static string GetTitle(int xp)
        {
            var title = Table[0].Title;
            foreach (var r in Table)
                if (xp >= r.Xp) title = r.Title;
            return title;
        }

        // Порог следующего ранга (для шкалы опыта в профиле); null — ранг максимальный
        public static int? GetNextThreshold(int xp)
        {
            foreach (var r in Table)
                if (xp < r.Xp) return r.Xp;
            return null;
        }
    }

    // ---------- Ученик ----------
    public class User
    {
        public int Id { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PasswordHash { get; set; } = string.Empty;
        public int Xp { get; set; }
        public int Hearts { get; set; } = 3;          // колонка осталась в БД; сердца теперь живут только в бою
        public bool IsPremium { get; set; }
        public bool FinalBossDefeated { get; set; }
        public int StreakDays { get; set; }
        public DateOnly? LastActivityDate { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public string AvatarCode { get; set; } = "hat";
        public string? SubscriptionPlan { get; set; }              // 1m | 3m | 1y | null
        public DateTime? FinalBossCooldownUntil { get; set; }      // пауза перед реваншем с Великим Искусителем

        public List<UserSubject> Subjects { get; set; } = new();
        public List<UserProgress> Progress { get; set; } = new();
        public List<UserMistake> Mistakes { get; set; } = new();
        public List<UserBookmark> Bookmarks { get; set; } = new();
        public List<UserAchievement> Achievements { get; set; } = new();
    }

    // ---------- Предмет (Первооснова) ----------
    public class Subject
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string MagicName { get; set; } = string.Empty;
        public string Symbol { get; set; } = string.Empty;
        public string MagicColor { get; set; } = string.Empty;
        public string WizardName { get; set; } = string.Empty;
        public string WizardMagic { get; set; } = string.Empty;
        public string ArtifactName { get; set; } = string.Empty;
        public int SortOrder { get; set; }

        public List<Level> Levels { get; set; } = new();
    }

    // ---------- Модуль (уровень) ----------
    public class Level
    {
        public int Id { get; set; }
        public int SubjectId { get; set; }
        public int Number { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }

        public Subject Subject { get; set; } = null!;
        public List<PathNode> Nodes { get; set; } = new();
    }

    // ---------- Узел тернистого пути ----------
    public class PathNode
    {
        public int Id { get; set; }
        public int LevelId { get; set; }
        public int OrderIndex { get; set; }
        public string NodeType { get; set; } = NodeTypes.Note;
        public string Title { get; set; } = string.Empty;
        public int? EgeTaskNumber { get; set; }
        public string? TheoryHtml { get; set; }
        public string? FormulaText { get; set; }     // теперь HTML: <sup>, <sub>, <br>
        public string? RememberText { get; set; }
        public int XpReward { get; set; } = 10;

        public Level Level { get; set; } = null!;
        public List<Question> Questions { get; set; } = new();
    }

    // ---------- Задание ЕГЭ ----------
    public class Question
    {
        public int Id { get; set; }
        public int SubjectId { get; set; }
        public int? NodeId { get; set; }
        public int EgeTaskNumber { get; set; }
        public string QuestionType { get; set; } = "choice";   // choice | input
        public byte Difficulty { get; set; } = 1;              // 1..3 (фаза боя)
        public string QuestionText { get; set; } = string.Empty;
        public string? OptionA { get; set; }
        public string? OptionB { get; set; }
        public string? OptionC { get; set; }
        public string? OptionD { get; set; }
        public string CorrectAnswer { get; set; } = string.Empty;
        public string Explanation { get; set; } = string.Empty;
        public string? Hint { get; set; }

        public Subject Subject { get; set; } = null!;
        public PathNode? Node { get; set; }
    }

    // ---------- Выбранная учеником книга ----------
    public class UserSubject
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public int SubjectId { get; set; }
        public DateTime SelectedAt { get; set; } = DateTime.Now;
        public int BossAttempts { get; set; }
        public bool BossDefeated { get; set; }
        public bool ArtifactObtained { get; set; }
        public DateTime? BossDefeatedAt { get; set; }
        public DateTime? BossCooldownUntil { get; set; }       // пауза перед реваншем с колдуном

        public User User { get; set; } = null!;
        public Subject Subject { get; set; } = null!;
    }

    // ---------- Прогресс по узлам ----------
    public class UserProgress
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public int NodeId { get; set; }
        public bool IsCompleted { get; set; }
        public int BestScore { get; set; }
        public int Attempts { get; set; }
        public DateTime? CompletedAt { get; set; }

        public User User { get; set; } = null!;
        public PathNode Node { get; set; } = null!;
    }

    // ---------- Работа над ошибками ----------
    public class UserMistake
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public int QuestionId { get; set; }
        public string? UserAnswer { get; set; }
        public string Source { get; set; } = "test";   // test | exam | boss | final | trial
        public bool IsResolved { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public User User { get; set; } = null!;
        public Question Question { get; set; } = null!;
    }

    // ---------- Закладки ----------
    public class UserBookmark
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public int NodeId { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public User User { get; set; } = null!;
        public PathNode Node { get; set; } = null!;
    }

    // ---------- Достижения ----------
    public class Achievement
    {
        public int Id { get; set; }
        public string Code { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public int XpReward { get; set; }
        public bool IsHidden { get; set; }
    }

    public class UserAchievement
    {
        public int UserId { get; set; }
        public int AchievementId { get; set; }
        public DateTime EarnedAt { get; set; } = DateTime.Now;

        public User User { get; set; } = null!;
        public Achievement Achievement { get; set; } = null!;
    }
}
