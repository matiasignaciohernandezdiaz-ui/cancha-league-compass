/* =====================================================================================
   CANCHAPRO AI — Esquema de base de datos (SQL Server)
   Base de datos destino : CanchaPro
   Generado con          : Entity Framework Core 10.0.15
                           dotnet ef migrations script --idempotent
   Migraciones incluidas : 20261127221610_InitialCreate
                           20261127230518_Authentication
                           20261128035921_ImageStorage
                           20261128044759_TournamentOrdering
                           20261128192323_NameKeys
                           20261128195933_MatchOrdering
                           20261129020231_UserInvitationsAndPhotos
   Etapa                 : invitaciones y fotos de usuario (primera entrega)

   IDEMPOTENTE: puede ejecutarse varias veces; cada migración se aplica solo si no figura
   en [__EFMigrationsHistory]. No crea ni elimina la base de datos y no borra datos.

   Requisito: la base de datos [CanchaPro] debe existir antes.
   Incluye la autenticación: credenciales en Users, RefreshTokens y AuditLogs.
   Incluye las imágenes subidas: TeamCrests y PlayerPhotos (Etapa 4).
   Incluye el orden de inscripción y de grupos en TournamentTeams (Etapa 5).
   Incluye las invitaciones (UserInvitations: solo el hash del token) y las fotos de usuario (UserPhotos).
   NameKeys exige Teams, Seasons y Tournaments vacías; si no, se detiene sin modificar nada.
   Si ya ejecutaste una versión anterior, solo se aplicarán las migraciones que falten.

   NO EDITAR A MANO. Regenerar con:
     dotnet tool run dotnet-ef migrations script --idempotent --project src/CanchaPro.Infrastructure `
       --startup-project src/CanchaPro.Infrastructure -o docs/sql/CanchaPro.sql
   (y volver a anteponer esta cabecera y el bloque de seguridad).
   ===================================================================================== */

-- Los índices filtrados exigen estas opciones (sqlcmd usa QUOTED_IDENTIFIER OFF por defecto).
SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
GO

-- Seguridad: si [CanchaPro] no existe o la conexión no está en ella, no se ejecuta nada
-- (evita crear las tablas por error en master u otra base).
IF DB_ID(N'CanchaPro') IS NULL
BEGIN
    RAISERROR(N'La base de datos [CanchaPro] no existe. Créala primero.', 16, 1);
    SET NOEXEC ON;
END;
GO
USE [CanchaPro];
GO
IF DB_NAME() <> N'CanchaPro'
BEGIN
    RAISERROR(N'La conexión no está en [CanchaPro]. Script detenido.', 16, 1);
    SET NOEXEC ON;
END;
GO
-- NameKeys: THROW solo detiene su propio lote; esta comprobación detiene el script completo.
IF OBJECT_ID(N'[Teams]') IS NOT NULL AND OBJECT_ID(N'[__EFMigrationsHistory]') IS NOT NULL
BEGIN
    IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = N'20261128192323_NameKeys')
       AND (EXISTS (SELECT 1 FROM [Teams]) OR EXISTS (SELECT 1 FROM [Seasons]) OR EXISTS (SELECT 1 FROM [Tournaments]))
    BEGIN
        RAISERROR(N'Migración NameKeys detenida: Teams, Seasons y Tournaments deben estar vacías. No se modificó nada.', 16, 1);
        SET NOEXEC ON;
    END;
END;
GO

-- ===================== Inicio del script generado por EF Core =====================

IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [Seasons] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(40) NOT NULL,
        [StartDate] date NOT NULL,
        [EndDate] date NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_Seasons] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Seasons_Dates] CHECK ([EndDate] >= [StartDate])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [Teams] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(40) NOT NULL,
        [Short] nchar(3) NOT NULL,
        [Coach] nvarchar(60) NOT NULL,
        [Description] nvarchar(500) NOT NULL,
        [Color] nvarchar(40) NOT NULL,
        [CrestUrl] nvarchar(500) NULL,
        [Status] nvarchar(20) NOT NULL,
        [CreatedAt] date NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_Teams] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [Tournaments] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(60) NOT NULL,
        [Description] nvarchar(500) NOT NULL,
        [SeasonId] uniqueidentifier NOT NULL,
        [Format] nvarchar(20) NOT NULL,
        [StartDate] date NOT NULL,
        [EndDate] date NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [GroupCount] int NULL,
        [QualifiersPerGroup] int NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_Tournaments] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Tournaments_Dates] CHECK ([EndDate] >= [StartDate]),
        CONSTRAINT [FK_Tournaments_Seasons_SeasonId] FOREIGN KEY ([SeasonId]) REFERENCES [Seasons] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [Players] (
        [Id] uniqueidentifier NOT NULL,
        [FirstName] nvarchar(40) NOT NULL,
        [LastName] nvarchar(40) NOT NULL,
        [TeamId] uniqueidentifier NOT NULL,
        [Position] nvarchar(10) NOT NULL,
        [Number] int NOT NULL,
        [BirthDate] date NULL,
        [Nationality] nvarchar(40) NOT NULL,
        [PhotoUrl] nvarchar(500) NULL,
        [Status] nvarchar(20) NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_Players] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Players_Number] CHECK ([Number] BETWEEN 1 AND 99),
        CONSTRAINT [FK_Players_Teams_TeamId] FOREIGN KEY ([TeamId]) REFERENCES [Teams] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [TournamentTeams] (
        [TournamentId] uniqueidentifier NOT NULL,
        [TeamId] uniqueidentifier NOT NULL,
        [GroupIndex] int NULL,
        CONSTRAINT [PK_TournamentTeams] PRIMARY KEY ([TournamentId], [TeamId]),
        CONSTRAINT [FK_TournamentTeams_Teams_TeamId] FOREIGN KEY ([TeamId]) REFERENCES [Teams] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_TournamentTeams_Tournaments_TournamentId] FOREIGN KEY ([TournamentId]) REFERENCES [Tournaments] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [Users] (
        [Id] uniqueidentifier NOT NULL,
        [Name] nvarchar(60) NOT NULL,
        [Email] nvarchar(120) NOT NULL,
        [PhotoUrl] nvarchar(500) NULL,
        [Active] bit NOT NULL,
        [TeamId] uniqueidentifier NULL,
        [DefaultTournamentId] uniqueidentifier NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_Users] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Users_Teams_TeamId] FOREIGN KEY ([TeamId]) REFERENCES [Teams] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Users_Tournaments_DefaultTournamentId] FOREIGN KEY ([DefaultTournamentId]) REFERENCES [Tournaments] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [Fines] (
        [Id] uniqueidentifier NOT NULL,
        [PlayerId] uniqueidentifier NULL,
        [TeamId] uniqueidentifier NULL,
        [Amount] int NOT NULL,
        [Reason] nvarchar(120) NOT NULL,
        [Date] date NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_Fines] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Fines_Amount] CHECK ([Amount] BETWEEN 1 AND 10000000),
        CONSTRAINT [CK_Fines_Target] CHECK (([PlayerId] IS NOT NULL AND [TeamId] IS NULL) OR ([PlayerId] IS NULL AND [TeamId] IS NOT NULL)),
        CONSTRAINT [FK_Fines_Players_PlayerId] FOREIGN KEY ([PlayerId]) REFERENCES [Players] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Fines_Teams_TeamId] FOREIGN KEY ([TeamId]) REFERENCES [Teams] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [Sanctions] (
        [Id] uniqueidentifier NOT NULL,
        [PlayerId] uniqueidentifier NOT NULL,
        [TeamId] uniqueidentifier NOT NULL,
        [TournamentId] uniqueidentifier NOT NULL,
        [Matches] int NOT NULL,
        [Reason] nvarchar(120) NOT NULL,
        [Date] date NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_Sanctions] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Sanctions_Matches] CHECK ([Matches] BETWEEN 1 AND 20),
        CONSTRAINT [FK_Sanctions_Players_PlayerId] FOREIGN KEY ([PlayerId]) REFERENCES [Players] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Sanctions_Teams_TeamId] FOREIGN KEY ([TeamId]) REFERENCES [Teams] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Sanctions_Tournaments_TournamentId] FOREIGN KEY ([TournamentId]) REFERENCES [Tournaments] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [Matches] (
        [Id] uniqueidentifier NOT NULL,
        [TournamentId] uniqueidentifier NOT NULL,
        [Stage] nvarchar(20) NOT NULL,
        [Round] int NOT NULL,
        [Group] int NULL,
        [HomeId] uniqueidentifier NOT NULL,
        [AwayId] uniqueidentifier NOT NULL,
        [Date] date NOT NULL,
        [Time] time NOT NULL,
        [Venue] nvarchar(80) NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [HomePenalties] int NULL,
        [AwayPenalties] int NULL,
        [Notes] nvarchar(500) NOT NULL,
        [RefereeId] uniqueidentifier NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_Matches] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Matches_Teams] CHECK ([HomeId] <> [AwayId]),
        CONSTRAINT [FK_Matches_Teams_AwayId] FOREIGN KEY ([AwayId]) REFERENCES [Teams] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Matches_Teams_HomeId] FOREIGN KEY ([HomeId]) REFERENCES [Teams] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Matches_Tournaments_TournamentId] FOREIGN KEY ([TournamentId]) REFERENCES [Tournaments] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_Matches_Users_RefereeId] FOREIGN KEY ([RefereeId]) REFERENCES [Users] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [NotificationReads] (
        [UserId] uniqueidentifier NOT NULL,
        [NotificationId] nvarchar(80) NOT NULL,
        [ReadAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_NotificationReads] PRIMARY KEY ([UserId], [NotificationId]),
        CONSTRAINT [FK_NotificationReads_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [UserRoles] (
        [UserId] uniqueidentifier NOT NULL,
        [Role] nvarchar(20) NOT NULL,
        CONSTRAINT [PK_UserRoles] PRIMARY KEY ([UserId], [Role]),
        CONSTRAINT [FK_UserRoles_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [MatchEvents] (
        [Id] uniqueidentifier NOT NULL,
        [MatchId] uniqueidentifier NOT NULL,
        [Type] nvarchar(20) NOT NULL,
        [Minute] int NOT NULL,
        [TeamId] uniqueidentifier NOT NULL,
        [PlayerId] uniqueidentifier NOT NULL,
        [AssistPlayerId] uniqueidentifier NULL,
        [PlayerInId] uniqueidentifier NULL,
        CONSTRAINT [PK_MatchEvents] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_MatchEvents_Minute] CHECK ([Minute] BETWEEN 0 AND 130),
        CONSTRAINT [FK_MatchEvents_Matches_MatchId] FOREIGN KEY ([MatchId]) REFERENCES [Matches] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_MatchEvents_Players_AssistPlayerId] FOREIGN KEY ([AssistPlayerId]) REFERENCES [Players] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_MatchEvents_Players_PlayerId] FOREIGN KEY ([PlayerId]) REFERENCES [Players] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_MatchEvents_Players_PlayerInId] FOREIGN KEY ([PlayerInId]) REFERENCES [Players] ([Id]) ON DELETE NO ACTION,
        CONSTRAINT [FK_MatchEvents_Teams_TeamId] FOREIGN KEY ([TeamId]) REFERENCES [Teams] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE TABLE [MatchSquads] (
        [MatchId] uniqueidentifier NOT NULL,
        [PlayerId] uniqueidentifier NOT NULL,
        [Side] nvarchar(10) NOT NULL,
        CONSTRAINT [PK_MatchSquads] PRIMARY KEY ([MatchId], [PlayerId]),
        CONSTRAINT [FK_MatchSquads_Matches_MatchId] FOREIGN KEY ([MatchId]) REFERENCES [Matches] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_MatchSquads_Players_PlayerId] FOREIGN KEY ([PlayerId]) REFERENCES [Players] ([Id]) ON DELETE NO ACTION
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Fines_PlayerId] ON [Fines] ([PlayerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Fines_TeamId] ON [Fines] ([TeamId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Matches_AwayId] ON [Matches] ([AwayId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Matches_HomeId] ON [Matches] ([HomeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Matches_RefereeId] ON [Matches] ([RefereeId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Matches_TournamentId_Date] ON [Matches] ([TournamentId], [Date]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_MatchEvents_AssistPlayerId] ON [MatchEvents] ([AssistPlayerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_MatchEvents_MatchId] ON [MatchEvents] ([MatchId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_MatchEvents_PlayerId] ON [MatchEvents] ([PlayerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_MatchEvents_PlayerInId] ON [MatchEvents] ([PlayerInId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_MatchEvents_TeamId] ON [MatchEvents] ([TeamId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_MatchSquads_PlayerId] ON [MatchSquads] ([PlayerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Players_TeamId_Number] ON [Players] ([TeamId], [Number]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Sanctions_PlayerId] ON [Sanctions] ([PlayerId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Sanctions_TeamId] ON [Sanctions] ([TeamId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Sanctions_TournamentId] ON [Sanctions] ([TournamentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Seasons_Name] ON [Seasons] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Teams_Name] ON [Teams] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Tournaments_SeasonId] ON [Tournaments] ([SeasonId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_TournamentTeams_TeamId] ON [TournamentTeams] ([TeamId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Users_DefaultTournamentId] ON [Users] ([DefaultTournamentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Users_Email] ON [Users] ([Email]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Users_TeamId] ON [Users] ([TeamId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127221610_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261127221610_InitialCreate', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127230518_Authentication'
)
BEGIN
    ALTER TABLE [Users] ADD [FailedLoginCount] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127230518_Authentication'
)
BEGIN
    ALTER TABLE [Users] ADD [LockoutEnd] datetimeoffset NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127230518_Authentication'
)
BEGIN
    ALTER TABLE [Users] ADD [PasswordHash] nvarchar(256) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127230518_Authentication'
)
BEGIN
    ALTER TABLE [Users] ADD [SecurityStamp] nvarchar(64) NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127230518_Authentication'
)
BEGIN
    CREATE TABLE [AuditLogs] (
        [Id] uniqueidentifier NOT NULL,
        [OccurredAt] datetimeoffset NOT NULL,
        [UserId] uniqueidentifier NULL,
        [Action] nvarchar(60) NOT NULL,
        [Outcome] nvarchar(20) NOT NULL,
        [IpAddress] nvarchar(45) NULL,
        [Details] nvarchar(200) NULL,
        CONSTRAINT [PK_AuditLogs] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127230518_Authentication'
)
BEGIN
    CREATE TABLE [RefreshTokens] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [TokenHash] nchar(64) NOT NULL,
        [FamilyId] uniqueidentifier NOT NULL,
        [CsrfHash] nchar(64) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [ExpiresAt] datetimeoffset NOT NULL,
        [FamilyExpiresAt] datetimeoffset NOT NULL,
        [UsedAt] datetimeoffset NULL,
        [RevokedAt] datetimeoffset NULL,
        [RevokedReason] nvarchar(40) NULL,
        CONSTRAINT [PK_RefreshTokens] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RefreshTokens_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127230518_Authentication'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_OccurredAt] ON [AuditLogs] ([OccurredAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127230518_Authentication'
)
BEGIN
    CREATE INDEX [IX_AuditLogs_UserId_OccurredAt] ON [AuditLogs] ([UserId], [OccurredAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127230518_Authentication'
)
BEGIN
    CREATE INDEX [IX_RefreshTokens_FamilyId] ON [RefreshTokens] ([FamilyId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127230518_Authentication'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RefreshTokens_TokenHash] ON [RefreshTokens] ([TokenHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127230518_Authentication'
)
BEGIN
    CREATE INDEX [IX_RefreshTokens_UserId] ON [RefreshTokens] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261127230518_Authentication'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261127230518_Authentication', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128035921_ImageStorage'
)
BEGIN
    CREATE TABLE [PlayerPhotos] (
        [PlayerId] uniqueidentifier NOT NULL,
        [Content] varbinary(max) NOT NULL,
        [ContentType] nvarchar(30) NOT NULL,
        [Width] int NOT NULL,
        [Height] int NOT NULL,
        [Hash] nvarchar(32) NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_PlayerPhotos] PRIMARY KEY ([PlayerId]),
        CONSTRAINT [CK_PlayerPhotos_Size] CHECK ([Width] BETWEEN 1 AND 4096 AND [Height] BETWEEN 1 AND 4096),
        CONSTRAINT [FK_PlayerPhotos_Players_PlayerId] FOREIGN KEY ([PlayerId]) REFERENCES [Players] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128035921_ImageStorage'
)
BEGIN
    CREATE TABLE [TeamCrests] (
        [TeamId] uniqueidentifier NOT NULL,
        [Content] varbinary(max) NOT NULL,
        [ContentType] nvarchar(30) NOT NULL,
        [Width] int NOT NULL,
        [Height] int NOT NULL,
        [Hash] nvarchar(32) NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_TeamCrests] PRIMARY KEY ([TeamId]),
        CONSTRAINT [CK_TeamCrests_Size] CHECK ([Width] BETWEEN 1 AND 4096 AND [Height] BETWEEN 1 AND 4096),
        CONSTRAINT [FK_TeamCrests_Teams_TeamId] FOREIGN KEY ([TeamId]) REFERENCES [Teams] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128035921_ImageStorage'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261128035921_ImageStorage', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128044759_TournamentOrdering'
)
BEGIN
    ALTER TABLE [TournamentTeams] ADD [EnrollOrder] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128044759_TournamentOrdering'
)
BEGIN
    ALTER TABLE [TournamentTeams] ADD [GroupPosition] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128044759_TournamentOrdering'
)
BEGIN
    CREATE UNIQUE INDEX [IX_TournamentTeams_TournamentId_EnrollOrder] ON [TournamentTeams] ([TournamentId], [EnrollOrder]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128044759_TournamentOrdering'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_TournamentTeams_TournamentId_GroupIndex_GroupPosition] ON [TournamentTeams] ([TournamentId], [GroupIndex], [GroupPosition]) WHERE [GroupIndex] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128044759_TournamentOrdering'
)
BEGIN
    EXEC(N'ALTER TABLE [TournamentTeams] ADD CONSTRAINT [CK_TournamentTeams_EnrollOrder] CHECK ([EnrollOrder] >= 0)');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128044759_TournamentOrdering'
)
BEGIN
    EXEC(N'ALTER TABLE [TournamentTeams] ADD CONSTRAINT [CK_TournamentTeams_Group] CHECK (([GroupIndex] IS NULL AND [GroupPosition] IS NULL) OR ([GroupIndex] IS NOT NULL AND [GroupPosition] IS NOT NULL AND [GroupIndex] BETWEEN 0 AND 7 AND [GroupPosition] BETWEEN 0 AND 63))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128044759_TournamentOrdering'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261128044759_TournamentOrdering', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128192323_NameKeys'
)
BEGIN
    IF EXISTS (SELECT 1 FROM [Teams]) OR EXISTS (SELECT 1 FROM [Seasons]) OR EXISTS (SELECT 1 FROM [Tournaments])
        THROW 50001, N'Migración NameKeys detenida: Teams, Seasons y Tournaments deben estar vacías. No se modificó nada.', 1;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128192323_NameKeys'
)
BEGIN
    DROP INDEX [IX_Tournaments_SeasonId] ON [Tournaments];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128192323_NameKeys'
)
BEGIN
    DROP INDEX [IX_Teams_Name] ON [Teams];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128192323_NameKeys'
)
BEGIN
    DROP INDEX [IX_Seasons_Name] ON [Seasons];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128192323_NameKeys'
)
BEGIN
    ALTER TABLE [Tournaments] ADD [NameKey] nvarchar(200) COLLATE Latin1_General_100_BIN2 NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128192323_NameKeys'
)
BEGIN
    ALTER TABLE [Teams] ADD [NameKey] nvarchar(200) COLLATE Latin1_General_100_BIN2 NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128192323_NameKeys'
)
BEGIN
    ALTER TABLE [Seasons] ADD [NameKey] nvarchar(200) COLLATE Latin1_General_100_BIN2 NOT NULL DEFAULT N'';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128192323_NameKeys'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Tournaments_SeasonId_NameKey] ON [Tournaments] ([SeasonId], [NameKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128192323_NameKeys'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Teams_NameKey] ON [Teams] ([NameKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128192323_NameKeys'
)
BEGIN
    CREATE UNIQUE INDEX [UX_Seasons_NameKey] ON [Seasons] ([NameKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128192323_NameKeys'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261128192323_NameKeys', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128195933_MatchOrdering'
)
BEGIN
    DROP INDEX [IX_MatchEvents_MatchId] ON [MatchEvents];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128195933_MatchOrdering'
)
BEGIN
    ALTER TABLE [MatchEvents] ADD [CreatedAt] datetimeoffset NOT NULL DEFAULT '0001-01-01T00:00:00.0000000+00:00';
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128195933_MatchOrdering'
)
BEGIN
    ALTER TABLE [Matches] ADD [BracketSlot] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128195933_MatchOrdering'
)
BEGIN
    EXEC(N'UPDATE [MatchEvents] SET [CreatedAt] = SYSUTCDATETIME();');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128195933_MatchOrdering'
)
BEGIN
    EXEC(N'WITH slots AS (
        SELECT [BracketSlot], ROW_NUMBER() OVER (PARTITION BY [TournamentId], [Round] ORDER BY [Date], [Time], [Id]) - 1 AS [Slot]
        FROM [Matches] WHERE [Stage] = ''eliminatoria'')
    UPDATE slots SET [BracketSlot] = [Slot];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128195933_MatchOrdering'
)
BEGIN
    CREATE INDEX [IX_MatchEvents_MatchId_Minute_CreatedAt] ON [MatchEvents] ([MatchId], [Minute], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128195933_MatchOrdering'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Matches_TournamentId_Round_BracketSlot] ON [Matches] ([TournamentId], [Round], [BracketSlot]) WHERE [BracketSlot] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128195933_MatchOrdering'
)
BEGIN
    EXEC(N'ALTER TABLE [Matches] ADD CONSTRAINT [CK_Matches_BracketSlot] CHECK (([Stage] = ''eliminatoria'' AND [BracketSlot] IS NOT NULL AND [BracketSlot] >= 0) OR ([Stage] <> ''eliminatoria'' AND [BracketSlot] IS NULL))');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128195933_MatchOrdering'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261128195933_MatchOrdering', N'10.0.15');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129020231_UserInvitationsAndPhotos'
)
BEGIN
    CREATE TABLE [UserInvitations] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] uniqueidentifier NOT NULL,
        [TokenHash] nchar(64) NOT NULL,
        [CreatedAt] datetimeoffset NOT NULL,
        [ExpiresAt] datetimeoffset NOT NULL,
        [UsedAt] datetimeoffset NULL,
        [RevokedAt] datetimeoffset NULL,
        [CreatedBy] uniqueidentifier NULL,
        CONSTRAINT [PK_UserInvitations] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_UserInvitations_Expiry] CHECK ([ExpiresAt] > [CreatedAt]),
        CONSTRAINT [FK_UserInvitations_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129020231_UserInvitationsAndPhotos'
)
BEGIN
    CREATE TABLE [UserPhotos] (
        [UserId] uniqueidentifier NOT NULL,
        [Content] varbinary(max) NOT NULL,
        [ContentType] nvarchar(30) NOT NULL,
        [Width] int NOT NULL,
        [Height] int NOT NULL,
        [Hash] nvarchar(32) NOT NULL,
        [UpdatedAt] datetimeoffset NOT NULL,
        CONSTRAINT [PK_UserPhotos] PRIMARY KEY ([UserId]),
        CONSTRAINT [CK_UserPhotos_Size] CHECK ([Width] BETWEEN 1 AND 4096 AND [Height] BETWEEN 1 AND 4096),
        CONSTRAINT [FK_UserPhotos_Users_UserId] FOREIGN KEY ([UserId]) REFERENCES [Users] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129020231_UserInvitationsAndPhotos'
)
BEGIN
    CREATE UNIQUE INDEX [IX_UserInvitations_TokenHash] ON [UserInvitations] ([TokenHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129020231_UserInvitationsAndPhotos'
)
BEGIN
    CREATE INDEX [IX_UserInvitations_UserId] ON [UserInvitations] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261129020231_UserInvitationsAndPhotos'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261129020231_UserInvitationsAndPhotos', N'10.0.15');
END;

COMMIT;
GO

SET NOEXEC OFF;
GO
