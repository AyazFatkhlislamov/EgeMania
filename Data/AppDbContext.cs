using EgeMania.Models;
using Microsoft.EntityFrameworkCore;

namespace EgeMania.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

        public DbSet<User> Users => Set<User>();
        public DbSet<Subject> Subjects => Set<Subject>();
        public DbSet<Level> Levels => Set<Level>();
        public DbSet<PathNode> PathNodes => Set<PathNode>();
        public DbSet<Question> Questions => Set<Question>();
        public DbSet<UserSubject> UserSubjects => Set<UserSubject>();
        public DbSet<UserProgress> UserProgress => Set<UserProgress>();
        public DbSet<UserMistake> UserMistakes => Set<UserMistake>();
        public DbSet<UserBookmark> UserBookmarks => Set<UserBookmark>();
        public DbSet<Achievement> Achievements => Set<Achievement>();
        public DbSet<UserAchievement> UserAchievements => Set<UserAchievement>();

        protected override void OnModelCreating(ModelBuilder b)
        {
            // Имена таблиц — строго как в init_egemania.sql
            b.Entity<User>().ToTable("Users");
            b.Entity<Subject>().ToTable("Subjects");
            b.Entity<Level>().ToTable("Levels");
            b.Entity<PathNode>().ToTable("PathNodes");
            b.Entity<Question>().ToTable("Questions");
            b.Entity<UserSubject>().ToTable("UserSubjects");
            b.Entity<UserProgress>().ToTable("UserProgress");
            b.Entity<UserMistake>().ToTable("UserMistakes");
            b.Entity<UserBookmark>().ToTable("UserBookmarks");
            b.Entity<Achievement>().ToTable("Achievements");
            b.Entity<UserAchievement>().ToTable("UserAchievements");

            // Составной первичный ключ
            b.Entity<UserAchievement>().HasKey(x => new { x.UserId, x.AchievementId });

            // Уникальные индексы (в БД они уже есть, здесь — для согласованности модели)
            b.Entity<User>().HasIndex(x => x.UserName).IsUnique();
            b.Entity<User>().HasIndex(x => x.Email).IsUnique();
            b.Entity<Subject>().HasIndex(x => x.Code).IsUnique();
            b.Entity<UserSubject>().HasIndex(x => new { x.UserId, x.SubjectId }).IsUnique();
            b.Entity<UserProgress>().HasIndex(x => new { x.UserId, x.NodeId }).IsUnique();
            b.Entity<UserBookmark>().HasIndex(x => new { x.UserId, x.NodeId }).IsUnique();

            // Столбцы VARCHAR/CHAR (не Unicode)
            b.Entity<Subject>().Property(x => x.Code).IsUnicode(false);
            b.Entity<Subject>().Property(x => x.MagicColor).IsUnicode(false);
            b.Entity<PathNode>().Property(x => x.NodeType).IsUnicode(false);
            b.Entity<Question>().Property(x => x.QuestionType).IsUnicode(false);
            b.Entity<UserMistake>().Property(x => x.Source).IsUnicode(false);
            b.Entity<Achievement>().Property(x => x.Code).IsUnicode(false);

            // Каскадное удаление — только от ученика, как в SQL-скрипте
            foreach (var fk in b.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
            {
                fk.DeleteBehavior = fk.PrincipalEntityType.ClrType == typeof(User)
                    ? DeleteBehavior.Cascade
                    : DeleteBehavior.Restrict;
            }
        }
    }
}
