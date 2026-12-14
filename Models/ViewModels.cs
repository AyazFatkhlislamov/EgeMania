using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace EgeMania.Models
{
    // ---------- Вход и регистрация ----------
    public class RegisterVm
    {
        [Required(ErrorMessage = "Введи имя ученика")]
        [StringLength(50, MinimumLength = 3, ErrorMessage = "Имя: от 3 до 50 символов")]
        public string UserName { get; set; } = "";

        // Локальная часть без двойных и крайних точек; домен — метки через точку; зона — от 2 букв.
        [Required(ErrorMessage = "Введи почту")]
        [RegularExpression(
            @"^[A-Za-zА-Яа-яЁё0-9_%+\-]+(\.[A-Za-zА-Яа-яЁё0-9_%+\-]+)*@([A-Za-zА-Яа-яЁё0-9]([A-Za-zА-Яа-яЁё0-9\-]*[A-Za-zА-Яа-яЁё0-9])?\.)+[A-Za-zА-Яа-яЁё]{2,}$",
            ErrorMessage = "Введи корректную почту (например, name@mail.ru)")]
        [StringLength(100, ErrorMessage = "Почта: не более 100 символов")]
        public string Email { get; set; } = "";

        [Required(ErrorMessage = "Придумай пароль")]
        [MinLength(6, ErrorMessage = "Минимум 6 символов")]
        public string Password { get; set; } = "";

        [Required(ErrorMessage = "Повтори пароль")]
        [Compare(nameof(Password), ErrorMessage = "Пароли не совпадают")]
        public string ConfirmPassword { get; set; } = "";
    }

    public class LoginVm
    {
        [Required(ErrorMessage = "Введи имя или почту")]
        public string Login { get; set; } = "";

        [Required(ErrorMessage = "Введи пароль")]
        public string Password { get; set; } = "";

        public bool RememberMe { get; set; } = true;
    }

    // ---------- Шапка ----------
    public class StudentBarVm
    {
        public string UserName { get; set; } = "";
        public string Rank { get; set; } = "";
        public int Xp { get; set; }
        public int Artifacts { get; set; }
        public bool IsPremium { get; set; }
        public string AvatarCode { get; set; } = "hat";
        public int StreakDays { get; set; }
    }

    // ---------- Главный зал ----------
    public class BookVm
    {
        public Subject Subject { get; set; } = null!;
        public bool Selected { get; set; }
        public bool Locked { get; set; }
        public bool BossDefeated { get; set; }
        public int Percent { get; set; }
        public bool Mandatory { get; set; }          // «Обязательная основа»
    }

    public class HallVm
    {
        public List<BookVm> Books { get; set; } = new();
        public int SelectedCount { get; set; }
        public int MaxBooks { get; set; }
        public bool IsPremium { get; set; }
    }

    // ---------- Тернистый путь ----------
    public class PathItem
    {
        public PathNode Node { get; set; } = null!;
        public bool Completed { get; set; }
        public bool Unlocked { get; set; }
    }

    public class PathVm
    {
        public Subject Subject { get; set; } = null!;
        public List<PathItem> Items { get; set; } = new();
        public int ActiveLevel { get; set; }
        public int? CurrentNodeId { get; set; }
        public int Percent { get; set; }
        public int Bookmarks { get; set; }
        public int Mistakes { get; set; }
        public bool BossDefeated { get; set; }
    }

    // ---------- Конспект и тест ----------
    public class QuestionDto
    {
        public int Id { get; set; }
        public int EgeNo { get; set; }
        public string Type { get; set; } = "";
        public string Text { get; set; } = "";
        public List<string> Options { get; set; } = new();

        public static QuestionDto From(Question q) => new()
        {
            Id = q.Id,
            EgeNo = q.EgeTaskNumber,
            Type = q.QuestionType,
            Text = q.QuestionText,
            Options = q.QuestionType == "choice"
                ? new[] { q.OptionA, q.OptionB, q.OptionC, q.OptionD }
                    .Where(o => o != null).Select(o => o!).ToList()
                : new List<string>()
        };
    }

    public class NoteVm
    {
        public PathNode Node { get; set; } = null!;
        public Subject Subject { get; set; } = null!;
        public bool Bookmarked { get; set; }
        public bool Completed { get; set; }
    }

    public class TestVm
    {
        public PathNode Node { get; set; } = null!;
        public Subject Subject { get; set; } = null!;
        public List<QuestionDto> Questions { get; set; } = new();
        public string Source { get; set; } = "test";
        public int PassPercent { get; set; }
    }

    public record AnswerRequest(int QuestionId, string? Answer, int? NodeId, string? Source);
    public record BookmarkRequest(int NodeId);
    public record BattleAnswerRequest(string? Answer);
    public record ArtifactRequest(string? Type);
    public record ShowAnswerRequest(int QuestionId);     // DEV-кнопка «Показать ответ»

    // ---------- Бой ----------
    public class BattleState
    {
        public bool IsFinal { get; set; }
        public int SubjectId { get; set; }
        public int BossNodeId { get; set; }
        public string BossName { get; set; } = "";
        public string BossTitle { get; set; } = "";
        public string ArtifactName { get; set; } = "";
        public int BossMaxHp { get; set; }
        public int BossHp { get; set; }
        public int Hearts { get; set; }
        public int StartHearts { get; set; }
        public int Combo { get; set; }
        public int ComboStrikes { get; set; }        // усиленных ударов за бой («Мастер комбо»)
        public int Correct { get; set; }
        public int Wrong { get; set; }
        public int CurrentQuestionId { get; set; }
        public List<int> UsedIds { get; set; } = new();
        public List<int> MistakeIds { get; set; } = new();
        public bool CloakUsed { get; set; }
        public bool WandUsed { get; set; }
        public bool BookUsed { get; set; }
        public bool MushroomUsed { get; set; }
        public bool Finished { get; set; }
        public bool Won { get; set; }
        public int XpGained { get; set; }
        public string RankBefore { get; set; } = "";
        public List<string> NewAchievements { get; set; } = new();

        [JsonIgnore]
        public int Phase => BossHp <= 0 || BossMaxHp <= 0
            ? 3
            : Math.Min(3, 1 + (BossMaxHp - BossHp) * 3 / BossMaxHp);
    }

    public class BattleVm
    {
        public BattleState State { get; set; } = null!;
        public QuestionDto Question { get; set; } = null!;
        public string Line { get; set; } = "";
    }

    public class BattleResultVm
    {
        public BattleState State { get; set; } = null!;
        public List<Question> Mistakes { get; set; } = new();
        public string RankNow { get; set; } = "";
        public int CooldownSeconds { get; set; }     // сколько ждать до реванша (0 — можно сразу)
        public string RetryUrl { get; set; } = "";   // куда вести кнопку «реванш»
    }

    // ---------- Профиль, алтарь, разделы ----------
    public class AchievementVm
    {
        public Achievement Achievement { get; set; } = null!;
        public bool Earned { get; set; }
    }

    public class ProfileVm
    {
        public User User { get; set; } = null!;
        public string Rank { get; set; } = "";
        public int? NextXp { get; set; }
        public int AcademyPercent { get; set; }
        public int BossesDefeated { get; set; }
        public int CompletedNodes { get; set; }
        public int MaxBooks { get; set; }
        public List<UserSubject> MageBook { get; set; } = new();
        public List<AchievementVm> Achievements { get; set; } = new();
        public int Artifacts { get; set; }
        public bool CanStartFinal { get; set; }
        public int Bookmarks { get; set; }
        public int OpenMistakes { get; set; }
    }

    // ---------- Настройки ----------
    public class SettingsVm
    {
        public User User { get; set; } = null!;
        public string Tab { get; set; } = "general";   // general | plan | about | contacts | help
        public SubscriptionPlan[] Plans { get; set; } = Array.Empty<SubscriptionPlan>();
        public SubscriptionPlan? Current { get; set; } // действующий тариф или null
        public string Version { get; set; } = "";
    }

    // ---------- Священный Алтарь ----------
    public class AltarSlotVm
    {
        public bool Filled { get; set; }
        public string ArtifactName { get; set; } = "";
        public string WizardName { get; set; } = "";
        public string SubjectName { get; set; } = "";
        public string Color { get; set; } = "#C5A15B";
        public string SubjectCode { get; set; } = "";
    }

    public class AltarVm
    {
        public List<AltarSlotVm> Slots { get; set; } = new();
        public int Obtained { get; set; }            // 0..4
        public bool CanStartFinal { get; set; }
        public bool FinalDefeated { get; set; }
    }

    public class LibraryVm
    {
        public List<PathNode> Notes { get; set; } = new();
        public List<PathNode> Bookmarks { get; set; } = new();
    }

    public class MistakeItemVm
    {
        public string SubjectName { get; set; } = "";
        public string Source { get; set; } = "";
        public string? UserAnswer { get; set; }
        public QuestionDto Question { get; set; } = null!;
    }

    public class MistakesVm
    {
        public List<MistakeItemVm> Items { get; set; } = new();
        public int? SubjectId { get; set; }
    }

    // ---------- Зал испытаний ----------
    public class TrialsVm
    {
        public List<Subject> Subjects { get; set; } = new();
        public int? SubjectId { get; set; }
        public int Count { get; set; } = 5;          // 5 или 10
        public int PoolSize { get; set; }            // сколько заданий доступно
        public int BonusXp { get; set; }             // бонус за прохождение без ошибок
        public int PassPercent { get; set; } = GameRules.TrialPassPercent;
        public bool Started { get; set; }
        public List<QuestionDto> Questions { get; set; } = new();
    }

    // Состояние испытания (хранится в сессии)
    public class TrialState
    {
        public int? SubjectId { get; set; }
        public List<int> Ids { get; set; } = new();
        public Dictionary<int, bool> Answers { get; set; } = new();
        public bool Finished { get; set; }
    }

    public class ArtifactsVm
    {
        public List<UserSubject> Items { get; set; } = new();
    }
}
