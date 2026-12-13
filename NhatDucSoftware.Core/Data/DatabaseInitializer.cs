using NhatDucSoftware.Core.Helpers;
using NhatDucSoftware.Core.Services;

namespace NhatDucSoftware.Core.Data;

public static class DatabaseInitializer
{
    private const string ShiftNumberMigrationId = "attendance_sessions_shift_v2";

    public static void Initialize()
    {
        using var connection = DbContext.CreateConnection();
        connection.Open();

        using (var ping = connection.CreateCommand())
        {
            ping.CommandText = "SELECT 1;";
            ping.ExecuteScalar();
        }

        using (var createEvaluations = connection.CreateCommand())
        {
            createEvaluations.CommandText = @"
CREATE TABLE IF NOT EXISTS StudentEvaluations (
    Id BIGSERIAL PRIMARY KEY,
    StudentId BIGINT NOT NULL,
    ClassId BIGINT NOT NULL,
    TeacherId BIGINT NOT NULL,
    Score NUMERIC(5,2) NULL,
    Comment TEXT NULL,
    CreatedAt TEXT NOT NULL
);";
            createEvaluations.ExecuteNonQuery();
        }

        using (var createPayRates = connection.CreateCommand())
        {
            createPayRates.CommandText = @"
CREATE TABLE IF NOT EXISTS TeacherClassPayRates (
    Id BIGSERIAL PRIMARY KEY,
    TeacherId BIGINT NOT NULL,
    ClassId BIGINT NOT NULL,
    PayPerShift NUMERIC(18,2) NOT NULL DEFAULT 100000,
    CONSTRAINT UQ_TeacherClassPayRates_TeacherId_ClassId UNIQUE (TeacherId, ClassId)
);";
            createPayRates.ExecuteNonQuery();
        }

        using (var createAppSettings = connection.CreateCommand())
        {
            createAppSettings.CommandText = @"
CREATE TABLE IF NOT EXISTS AppSettings (
    SettingKey TEXT PRIMARY KEY,
    SettingValue TEXT NOT NULL,
    UpdatedAt TEXT NOT NULL
);";
            createAppSettings.ExecuteNonQuery();
        }

        EnsureSchemaMigrationsTable(connection);
        MigrateAttendanceSessionsShiftNumber(connection);
        MigrateStudentBalanceColumn(connection);
        MigrateStudentBalanceHistoryTable(connection);
        MigrateClassInactiveFromWeekColumn(connection);
        MigrateTeacherProfileColumns(connection);
        MigrateTeacherRoleColumns(connection);
        MigrateTimesheetWorkPlaceColumn(connection);
        MigrateTeacherPayAdjustmentsTable(connection);
        MigrateTeacherPayrollEmailLogsTable(connection);
        MigrateStudentTuitionDiscountsTable(connection);
        MigrateDataProtectionKeysTable(connection);
        MigrateExpensesTable(connection);
        MigrateIncomesTable(connection);
        MigrateCourseFeeHistoryTable(connection);
        MigrateAnnouncementsTable(connection);
        MigratePlaintextPasswords(connection);
        MigrateUserPlainPassword(connection);
        MigrateHomeworkTables(connection);
        MigrateHomeworkWorkText(connection);
        MigrateHomeworkPublicToken(connection);
        MigrateHomeworkSlipAccess(connection);
        MigrateZaloChatsTable(connection);
    }

    private static void MigrateZaloChatsTable(System.Data.Common.DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = ZaloChatSql.CreateTable;
        command.ExecuteNonQuery();
        using var addColumn = connection.CreateCommand();
        addColumn.CommandText = ZaloChatSql.AddClassColumn;
        addColumn.ExecuteNonQuery();
        using var addBotKey = connection.CreateCommand();
        addBotKey.CommandText = ZaloChatSql.AddBotKeyColumn;
        addBotKey.ExecuteNonQuery();
    }

    private static void MigrateHomeworkPublicToken(Npgsql.NpgsqlConnection connection)
    {
        using (var addColumn = connection.CreateCommand())
        {
            addColumn.CommandText = "ALTER TABLE HomeworkAssignments ADD COLUMN IF NOT EXISTS PublicToken TEXT;";
            addColumn.ExecuteNonQuery();
        }

        var ids = new List<int>();
        using (var list = connection.CreateCommand())
        {
            list.CommandText = HomeworkSql.ListMissingPublicTokens;
            using var reader = list.ExecuteReader();
            while (reader.Read())
            {
                ids.Add(Convert.ToInt32(reader.GetValue(0)));
            }
        }

        foreach (var id in ids)
        {
            using var update = connection.CreateCommand();
            update.CommandText = HomeworkSql.SetPublicToken;
            update.Parameters.AddWithValue("@token", HomeworkPublicToken.Create());
            update.Parameters.AddWithValue("@id", id);
            update.ExecuteNonQuery();
        }

        using var index = connection.CreateCommand();
        index.CommandText = HomeworkSql.PublicTokenIndex;
        index.ExecuteNonQuery();
    }

    private static void MigrateHomeworkSlipAccess(Npgsql.NpgsqlConnection connection)
    {
        using (var students = connection.CreateCommand())
        {
            students.CommandText = "ALTER TABLE Students ADD COLUMN IF NOT EXISTS SlipPassword TEXT;";
            students.ExecuteNonQuery();
        }

        using (var submissions = connection.CreateCommand())
        {
            submissions.CommandText = HomeworkSql.AddSlipTokenColumn;
            submissions.ExecuteNonQuery();
        }

        using var index = connection.CreateCommand();
        index.CommandText = HomeworkSql.SlipTokenIndex;
        index.ExecuteNonQuery();
    }

    private static void MigrateHomeworkWorkText(System.Data.Common.DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "ALTER TABLE HomeworkSubmissions ADD COLUMN IF NOT EXISTS WorkText TEXT;";
        command.ExecuteNonQuery();

        using var savedAt = connection.CreateCommand();
        savedAt.CommandText = NhatDucSoftware.Core.Services.HomeworkSql.AddWorkTextSavedAtColumn;
        savedAt.ExecuteNonQuery();

        using var stamp = connection.CreateCommand();
        stamp.CommandText = NhatDucSoftware.Core.Services.HomeworkSql.StampUngradedLegacyWorkText;
        var stampedAt = stamp.CreateParameter();
        stampedAt.ParameterName = "@savedAt";
        stampedAt.Value = DateTime.UtcNow.ToString("o");
        stamp.Parameters.Add(stampedAt);
        stamp.ExecuteNonQuery();
    }

    private static void MigrateHomeworkTables(System.Data.Common.DbConnection connection)
    {
        foreach (var statement in HomeworkSchema.CreateTables.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            using var command = connection.CreateCommand();
            command.CommandText = statement;
            command.ExecuteNonQuery();
        }
    }

    private static void MigrateAnnouncementsTable(System.Data.Common.DbConnection connection)
    {
        using var createTable = connection.CreateCommand();
        createTable.CommandText = @"
CREATE TABLE IF NOT EXISTS Announcements (
    Id BIGSERIAL PRIMARY KEY,
    Title TEXT NOT NULL,
    Content TEXT NOT NULL,
    ImageData BYTEA NULL,
    ImageContentType TEXT NULL,
    ImageFileName TEXT NULL,
    CreatedAt TEXT NOT NULL,
    CreatedBy TEXT NULL
);";
        createTable.ExecuteNonQuery();

        using var addAudience = connection.CreateCommand();
        addAudience.CommandText = "ALTER TABLE Announcements ADD COLUMN IF NOT EXISTS Audience TEXT NOT NULL DEFAULT 'All';";
        addAudience.ExecuteNonQuery();

        // Which user has opened which post, for the notification bell.
        using var createReads = connection.CreateCommand();
        createReads.CommandText = @"
CREATE TABLE IF NOT EXISTS AnnouncementReads (
    AnnouncementId BIGINT NOT NULL REFERENCES Announcements(Id) ON DELETE CASCADE,
    UserId BIGINT NOT NULL,
    ReadAt TEXT NOT NULL,
    PRIMARY KEY (AnnouncementId, UserId)
);";
        createReads.ExecuteNonQuery();
    }

    private static void MigrateUserPlainPassword(Npgsql.NpgsqlConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "ALTER TABLE Users ADD COLUMN IF NOT EXISTS PlainPassword TEXT;";
        command.ExecuteNonQuery();
    }

    private static void MigratePlaintextPasswords(Npgsql.NpgsqlConnection connection)
    {
        var rows = new List<(int Id, string Password)>();
        using (var select = connection.CreateCommand())
        {
            select.CommandText = "SELECT Id, PasswordHash FROM Users;";
            using var reader = select.ExecuteReader();
            while (reader.Read())
            {
                var stored = reader.GetString(1);
                if (!PasswordHasher.IsHashed(stored))
                {
                    rows.Add((Convert.ToInt32(reader.GetValue(0)), stored));
                }
            }
        }

        foreach (var (id, password) in rows)
        {
            using var update = connection.CreateCommand();
            update.CommandText = "UPDATE Users SET PasswordHash = @hash WHERE Id = @id AND PasswordHash = @current;";
            update.Parameters.AddWithValue("@hash", PasswordHasher.Hash(password));
            update.Parameters.AddWithValue("@id", id);
            update.Parameters.AddWithValue("@current", password);
            update.ExecuteNonQuery();
        }
    }

    private static void MigrateCourseFeeHistoryTable(System.Data.Common.DbConnection connection)
    {
        using (var createTable = connection.CreateCommand())
        {
            createTable.CommandText = @"
CREATE TABLE IF NOT EXISTS CourseFeeHistory (
    Id BIGSERIAL PRIMARY KEY,
    CourseId BIGINT NOT NULL,
    TuitionFee NUMERIC(18,2) NOT NULL,
    EffectiveFrom DATE NOT NULL,
    CreatedAt TEXT NOT NULL,
    CONSTRAINT UQ_CourseFeeHistory_CourseId_EffectiveFrom UNIQUE (CourseId, EffectiveFrom)
);";
            createTable.ExecuteNonQuery();
        }

        using var seed = connection.CreateCommand();
        seed.CommandText = @"
INSERT INTO CourseFeeHistory(CourseId, TuitionFee, EffectiveFrom, CreatedAt)
SELECT c.Id, c.TuitionFee, DATE '1900-01-01', @createdAt
FROM Courses c
WHERE NOT EXISTS (
    SELECT 1 FROM CourseFeeHistory h WHERE h.CourseId = c.Id
);";
        AddParameter(seed, "@createdAt", DateTime.UtcNow.ToString("o"));
        seed.ExecuteNonQuery();
    }

    private static void MigrateExpensesTable(System.Data.Common.DbConnection connection)
    {
        using var createTable = connection.CreateCommand();
        createTable.CommandText = @"
CREATE TABLE IF NOT EXISTS Expenses (
    Id BIGSERIAL PRIMARY KEY,
    ExpenseDate TEXT NOT NULL,
    Amount NUMERIC(18,2) NOT NULL,
    Category TEXT NOT NULL,
    Note TEXT NULL,
    PaidBy TEXT NULL,
    InvoiceNumber TEXT NULL,
    AttachmentFileId TEXT NULL,
    AttachmentFileName TEXT NULL,
    AttachmentUrl TEXT NULL,
    CreatedAt TEXT NOT NULL,
    CreatedBy TEXT NULL
);";
        createTable.ExecuteNonQuery();
    }

    private static void MigrateIncomesTable(System.Data.Common.DbConnection connection)
    {
        using var createTable = connection.CreateCommand();
        createTable.CommandText = @"
CREATE TABLE IF NOT EXISTS Incomes (
    Id BIGSERIAL PRIMARY KEY,
    IncomeDate TEXT NOT NULL,
    IncomeType TEXT NOT NULL,
    Title TEXT NOT NULL,
    Amount NUMERIC(18,2) NOT NULL,
    Note TEXT NULL,
    CollectedBy TEXT NULL,
    StudentCount INTEGER NULL,
    PricePerLesson NUMERIC(18,2) NULL,
    SalaryPerLesson NUMERIC(18,2) NULL,
    CreatedAt TEXT NOT NULL,
    CreatedBy TEXT NULL
);";
        createTable.ExecuteNonQuery();
    }

    private static void MigrateDataProtectionKeysTable(System.Data.Common.DbConnection connection)
    {
        using var createTable = connection.CreateCommand();
        createTable.CommandText = @"
CREATE TABLE IF NOT EXISTS DataProtectionKeys (
    Id BIGSERIAL PRIMARY KEY,
    FriendlyName TEXT NULL,
    Xml TEXT NOT NULL
);";
        createTable.ExecuteNonQuery();
    }

    private static void MigrateStudentTuitionDiscountsTable(System.Data.Common.DbConnection connection)
    {
        using var createTable = connection.CreateCommand();
        createTable.CommandText = @"
CREATE TABLE IF NOT EXISTS StudentTuitionDiscounts (
    Id BIGSERIAL PRIMARY KEY,
    StudentId BIGINT NOT NULL,
    Month INTEGER NOT NULL,
    Year INTEGER NOT NULL,
    DiscountPercent NUMERIC(5,2) NOT NULL DEFAULT 0,
    Note TEXT,
    CreatedBy BIGINT NOT NULL,
    CreatedAt TEXT NOT NULL,
    CONSTRAINT UQ_StudentTuitionDiscounts_StudentId_Month_Year UNIQUE (StudentId, Month, Year)
);";
        createTable.ExecuteNonQuery();

        using var addNote = connection.CreateCommand();
        addNote.CommandText = @"
ALTER TABLE StudentTuitionDiscounts
ADD COLUMN IF NOT EXISTS Note TEXT;";
        addNote.ExecuteNonQuery();
    }

    private static void MigrateTeacherRoleColumns(System.Data.Common.DbConnection connection)
    {
        using (var addCenter = connection.CreateCommand())
        {
            addCenter.CommandText = "ALTER TABLE Teachers ADD COLUMN IF NOT EXISTS IsCenterTeacher BOOLEAN NOT NULL DEFAULT TRUE;";
            addCenter.ExecuteNonQuery();
        }

        using var addPreschool = connection.CreateCommand();
        addPreschool.CommandText = "ALTER TABLE Teachers ADD COLUMN IF NOT EXISTS IsPreschoolTeacher BOOLEAN NOT NULL DEFAULT FALSE;";
        addPreschool.ExecuteNonQuery();

        using var addBankQr = connection.CreateCommand();
        addBankQr.CommandText = @"
ALTER TABLE Teachers ADD COLUMN IF NOT EXISTS BankQrImage BYTEA NULL;
ALTER TABLE Teachers ADD COLUMN IF NOT EXISTS BankQrContentType TEXT NULL;";
        addBankQr.ExecuteNonQuery();
    }

    private static void MigrateTimesheetWorkPlaceColumn(System.Data.Common.DbConnection connection)
    {
        using var addColumn = connection.CreateCommand();
        addColumn.CommandText = "ALTER TABLE TeacherTimesheets ADD COLUMN IF NOT EXISTS WorkPlace TEXT;";
        addColumn.ExecuteNonQuery();
    }

    private static void MigrateTeacherPayAdjustmentsTable(System.Data.Common.DbConnection connection)
    {
        using var createTable = connection.CreateCommand();
        createTable.CommandText = @"
CREATE TABLE IF NOT EXISTS TeacherPayAdjustments (
    Id BIGSERIAL PRIMARY KEY,
    TeacherId BIGINT NOT NULL,
    Year INTEGER NOT NULL,
    Month INTEGER NOT NULL,
    ShiftCount INTEGER NOT NULL,
    PayPerShift NUMERIC(18,2) NOT NULL,
    Note TEXT NULL,
    CreatedByUserId BIGINT NOT NULL,
    CreatedByUsername TEXT NOT NULL,
    CreatedAt TEXT NOT NULL
);";
        createTable.ExecuteNonQuery();
    }

    private static void MigrateTeacherPayrollEmailLogsTable(System.Data.Common.DbConnection connection)
    {
        using var createTable = connection.CreateCommand();
        createTable.CommandText = @"
CREATE TABLE IF NOT EXISTS TeacherPayrollEmailLogs (
    Id BIGSERIAL PRIMARY KEY,
    TeacherId BIGINT NOT NULL,
    Year INTEGER NOT NULL,
    Month INTEGER NOT NULL,
    FromEmail TEXT NULL,
    ToEmail TEXT NOT NULL,
    Subject TEXT NOT NULL,
    HtmlBody TEXT NOT NULL,
    AttachmentFileName TEXT NULL,
    MessageId TEXT NULL,
    GmailMessageId TEXT NULL,
    TotalShifts INTEGER NOT NULL DEFAULT 0,
    TotalPay NUMERIC(18,2) NOT NULL DEFAULT 0,
    SentByUsername TEXT NULL,
    SentAt TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_TeacherPayrollEmailLogs_Period
    ON TeacherPayrollEmailLogs (Year, Month, TeacherId);";
        createTable.ExecuteNonQuery();
    }

    private static void MigrateClassInactiveFromWeekColumn(System.Data.Common.DbConnection connection)
    {
        using var addColumn = connection.CreateCommand();
        addColumn.CommandText = @"
ALTER TABLE Classes
ADD COLUMN IF NOT EXISTS InactiveFromWeekStart TEXT;";
        addColumn.ExecuteNonQuery();
    }

    private static void MigrateTeacherProfileColumns(System.Data.Common.DbConnection connection)
    {
        using (var addDob = connection.CreateCommand())
        {
            addDob.CommandText = @"
ALTER TABLE Teachers
ADD COLUMN IF NOT EXISTS DateOfBirth TEXT;";
            addDob.ExecuteNonQuery();
        }

        using (var addAddress = connection.CreateCommand())
        {
            addAddress.CommandText = @"
ALTER TABLE Teachers
ADD COLUMN IF NOT EXISTS Address TEXT;";
            addAddress.ExecuteNonQuery();
        }

        using (var addQualification = connection.CreateCommand())
        {
            addQualification.CommandText = @"
ALTER TABLE Teachers
ADD COLUMN IF NOT EXISTS Qualification TEXT;";
            addQualification.ExecuteNonQuery();
        }

        using (var addSubjects = connection.CreateCommand())
        {
            addSubjects.CommandText = @"
ALTER TABLE Teachers
ADD COLUMN IF NOT EXISTS TeachingSubjects TEXT;";
            addSubjects.ExecuteNonQuery();
        }

        using (var createMaterials = connection.CreateCommand())
        {
            createMaterials.CommandText = @"
CREATE TABLE IF NOT EXISTS TeacherMaterials (
    Id BIGSERIAL PRIMARY KEY,
    TeacherId BIGINT NOT NULL,
    SubjectName TEXT NOT NULL,
    FileName TEXT NOT NULL,
    DriveFileId TEXT NOT NULL,
    DriveWebViewLink TEXT,
    UploadedAt TEXT NOT NULL
);";
            createMaterials.ExecuteNonQuery();
        }
    }

    private static void MigrateStudentBalanceColumn(System.Data.Common.DbConnection connection)
    {
        using var addColumn = connection.CreateCommand();
        addColumn.CommandText = @"
ALTER TABLE Students
ADD COLUMN IF NOT EXISTS Balance NUMERIC(18,2) NOT NULL DEFAULT 0;";
        addColumn.ExecuteNonQuery();
    }

    private static void MigrateStudentBalanceHistoryTable(System.Data.Common.DbConnection connection)
    {
        using var createTable = connection.CreateCommand();
        createTable.CommandText = @"
CREATE TABLE IF NOT EXISTS StudentBalanceHistory (
    Id BIGSERIAL PRIMARY KEY,
    StudentId BIGINT NOT NULL,
    OldBalance NUMERIC(18,2) NOT NULL,
    NewBalance NUMERIC(18,2) NOT NULL,
    UpdatedAt TEXT NOT NULL,
    UpdatedBy BIGINT NOT NULL
);";
        createTable.ExecuteNonQuery();
    }

    private static void EnsureSchemaMigrationsTable(System.Data.Common.DbConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = @"
CREATE TABLE IF NOT EXISTS SchemaMigrations (
    Id TEXT PRIMARY KEY,
    AppliedAt TEXT NOT NULL
);";
        command.ExecuteNonQuery();
    }

    private static bool IsMigrationApplied(System.Data.Common.DbConnection connection, string migrationId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM SchemaMigrations WHERE Id = @id;";
        AddParameter(command, "@id", migrationId);
        return Convert.ToInt32(command.ExecuteScalar()) > 0;
    }

    private static void MarkMigrationApplied(System.Data.Common.DbConnection connection, string migrationId)
    {
        using var command = connection.CreateCommand();
        command.CommandText = @"
INSERT INTO SchemaMigrations(Id, AppliedAt)
VALUES(@id, @appliedAt)
ON CONFLICT(Id) DO NOTHING;";
        AddParameter(command, "@id", migrationId);
        AddParameter(command, "@appliedAt", DateTime.UtcNow.ToString("o"));
        command.ExecuteNonQuery();
    }

    private static void AddParameter(System.Data.Common.DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }

    private static void MigrateAttendanceSessionsShiftNumber(System.Data.Common.DbConnection connection)
    {
        using (var addColumn = connection.CreateCommand())
        {
            addColumn.CommandText = @"
ALTER TABLE AttendanceSessions
ADD COLUMN IF NOT EXISTS ShiftNumber INTEGER NOT NULL DEFAULT 1;";
            addColumn.ExecuteNonQuery();
        }

        using (var createIndex = connection.CreateCommand())
        {
            createIndex.CommandText = @"
CREATE UNIQUE INDEX IF NOT EXISTS UQ_AttendanceSessions_ClassId_SessionDate_ShiftNumber
ON AttendanceSessions(ClassId, SessionDate, ShiftNumber);";
            createIndex.ExecuteNonQuery();
        }

        if (IsMigrationApplied(connection, ShiftNumberMigrationId))
        {
            return;
        }

        // One-time cleanup: remove only exact duplicates (same class, date AND shift).
        // Never collapse multiple shifts on the same day — that was the previous bug.
        using (var dedupeRecords = connection.CreateCommand())
        {
            dedupeRecords.CommandText = @"
DELETE FROM AttendanceRecords
WHERE SessionId IN (
    SELECT s.Id
    FROM AttendanceSessions s
    WHERE s.Id NOT IN (
        SELECT DISTINCT ON (ClassId, SessionDate, ShiftNumber) Id
        FROM AttendanceSessions
        ORDER BY ClassId, SessionDate, ShiftNumber, Id DESC
    )
);";
            dedupeRecords.ExecuteNonQuery();
        }

        using (var dedupeSessions = connection.CreateCommand())
        {
            dedupeSessions.CommandText = @"
DELETE FROM AttendanceSessions
WHERE Id NOT IN (
    SELECT DISTINCT ON (ClassId, SessionDate, ShiftNumber) Id
    FROM AttendanceSessions
    ORDER BY ClassId, SessionDate, ShiftNumber, Id DESC
);";
            dedupeSessions.ExecuteNonQuery();
        }

        MarkMigrationApplied(connection, ShiftNumberMigrationId);
    }
}
