using GakumasRpcLocalization;
using System.Text.RegularExpressions;
using DiscordRPC;
using GakumasGameState;

namespace GakumasDiscordPresence;

internal sealed record ProduceOutcome(string Name, ProduceAuditionKind Kind, string TextKey);

internal sealed partial record Activity(string Details, string? State = null)
{
    private const int MaxTextLength = 128;
    private const string MainStoryKey = "activity.storyMain";
    private const string IdolStoryKey = "activity.storyIdol";
    private const string SupportStoryKey = "activity.storySupport";
    private const string EventStoryKey = "activity.storyEvent";
    private const string ProducerRankingKey = "activity.producerRanking";
    private const string TowerKey = "activity.tower";
    private const string ContestKey = "activity.contest";
    private static Activity PlayingFallback => new(Text.Get("activity.playing"));
    private static readonly HashSet<string> IdolIdsWithImage =
        ["amao", "atbm", "fktn", "hkne", "hmsz", "hrnm", "hski", "hume", "jsna", "kcna", "kllj", "nasr", "shro", "ssmk", "ttmr"];

    public ActivityType Type { get; init; }
    public PlaybackProgress? Playback { get; init; }
    public string? SmallImageKey { get; private init; }
    internal ProduceAuditionKind? ProduceAuditionStage { get; init; }
    internal ProduceAuditionKind? ProduceCountdownStage { get; init; }
    internal ProduceAuditionKind? ProducePendingAuditionStage { get; init; }
    internal ProduceOutcome? ProduceOutcome { get; init; }

    public static Activity? FromReadResult(GameStateReadResult result) => result.Status switch
    {
        GameStateReadStatus.Ready => FromGameState(result.State) ?? PlayingFallback,
        GameStateReadStatus.SceneUnavailable => PlayingFallback,
        GameStateReadStatus.Starting or GameStateReadStatus.ProbeUnavailable or GameStateReadStatus.Stale or
            GameStateReadStatus.ReadFailed when result.GameStartedAt is not null => PlayingFallback,
        _ => null,
    };

    public static Activity? FromScreenTitle(GameStateReadResult result) =>
        result.Status is GameStateReadStatus.Ready or GameStateReadStatus.SceneUnavailable &&
            FormatText(result.State?.Screen?.ForegroundTitle) is { } title ? new Activity(title) : null;

    public static Activity? FromGameState(GameState? state) =>
        state is null ? null : DescribeGameState(state) ?? PlayingFallback;

    private static Activity? DescribeGameState(GameState state)
    {
        var screen = state.Screen;
        if (screen?.ExamReplay is { } replay)
            return replay.Origin switch
            {
                ExamReplayOrigin.ProducerRanking => DescribeRankingReplay(Text.Get(ProducerRankingKey), replay),
                ExamReplayOrigin.ProduceScenarioRanking => DescribeRankingReplay(
                    GetProduceScenarioRankingTitle(replay.Scenario) ?? FormatText(screen.Title), replay),
                ExamReplayOrigin.TopsRanking => DescribeRankingReplay(FormatText(replay.TopsTitle), replay),
                _ => FromTitle(screen),
            };
        if (state.SceneKind == GameSceneKind.Tops)
            return DescribeTopsProgress(state.TopsProgress, screen);
        if (state.Live is { Origin: LiveOrigin.Produce } produceLive)
            return FormatProduceScenario(produceLive.ProduceScenario) is { } liveDetails
                ? DescribeLivePlayback(liveDetails, produceLive) : null;
        if (screen?.LiveReady is { Origin: LiveOrigin.Produce } produceLiveReady)
            return FormatProduceScenario(produceLiveReady.ProduceScenario) is { } readyDetails
                ? DescribeLiveReady(readyDetails, produceLiveReady) : null;

        if (screen?.Kind == GameScreenKind.MusicPlayer)
            return DescribeMusicPlayer(screen.MusicPlayer);
        if (screen is { Kind: GameScreenKind.MediaMoviePlayback, MediaMoviePlayback: { } movie })
            return DescribeMediaMovie(movie);
        if (screen?.Presenter == ScreenIds.StoryPlayerScreen)
            return screen.Story is { } story ? DescribeStoryFromSection(screen, story) ?? FromTitle(screen) : FromTitle(screen);

        var menuSection = state.MenuSection;
        if (menuSection == GameMenuSection.Event)
            return new Activity(Text.Get("activity.event"), FormatText(screen?.EventTitle));
        if (menuSection == GameMenuSection.LivePhotography || screen?.Kind == GameScreenKind.LiveSongSelection ||
            (state.Live?.Origin ?? screen?.LiveReady?.Origin) == LiveOrigin.Roster)
            return DescribeLivePhotography(state);
        if (screen?.Overlay is { Id: ScreenIds.RosterIdolMusicOverlay, Title: { } heading } &&
            FormatText(heading) is { } musicHeading)
            return new Activity(musicHeading);
        if (menuSection == GameMenuSection.IdolPhotography)
            return new Activity(Text.Get("activity.idolPhotography"), screen?.Kind == GameScreenKind.PhotographyCapture
                ? FormatState(screen.Photography?.Location?.Name) : null);
        if (menuSection == GameMenuSection.IdolDearness && screen is not null)
        {
            var character = FormatText(screen.Kind switch
            {
                GameScreenKind.IdolDearnessTop => screen.Title,
                GameScreenKind.IdolDearnessMap => screen.IdolDearnessMap?.DisplayedCharacterName,
                _ => screen.NavigationCharacterName,
            });
            return new Activity(Text.Get("activity.dearness"), character)
                .WithIdol(screen.IdolDearnessMap?.CharacterId ?? screen.NavigationCharacterId, character);
        }
        if (menuSection == GameMenuSection.Work)
        {
            var title = screen is { Kind: GameScreenKind.WorkTop or GameScreenKind.WorkSelection } ? screen.Title : null;
            return new Activity(FormatText(title) ?? Text.Get("activity.work"));
        }
        if (menuSection == GameMenuSection.Media)
            return new Activity(Text.Get("activity.media"), screen?.Kind switch
            {
                GameScreenKind.MediaMovieList or GameScreenKind.MediaComicList or
                    GameScreenKind.MediaFourPanelComicList => FormatText(screen.Title),
                _ => null,
            });
        if (GetMenuSectionTitle(menuSection) is { } menuTitle)
            return new Activity(menuTitle, FormatState(state.Live?.DisplayedTitle, state.Live?.CharacterName))
                .WithIdol(state.Live?.CharacterId, state.Live?.CharacterName);
        if (state.SceneKind == GameSceneKind.OutGame)
        {
            if (screen is { Kind: GameScreenKind.Gasha } or { IsGashaTabChild: true })
                return new Activity(Text.Get("activity.gasha"));
            if (ScreenCatalog.GetContestSection(screen) is { } contestSection)
                return DescribeContestNavigation(screen!, contestSection);
            if (GetStorySectionKey(ScreenCatalog.GetStorySection(screen)) is { } storySectionTitle)
                return new Activity(Text.Get(storySectionTitle));
            if (screen is not null && ScreenCatalog.IsProducePreparation(screen))
                return DescribeProducePreparation(screen);
            if (GetIdolSectionTitle(screen) is { } idolSectionTitle)
                return new Activity(idolSectionTitle);
            if (screen is
                {
                    HomePage: HomePage.Story or HomePage.Idol or HomePage.Home or HomePage.Pvp,
                })
                return new Activity(Text.Get("activity.home"));
        }

        if (state.SceneKind == GameSceneKind.Tower)
            return screen?.Kind switch
            {
                GameScreenKind.TowerExam => DescribeTower(screen, isChallenging: true),
                GameScreenKind.TowerResult => DescribeTower(screen, isChallenging: false),
                _ => new Activity(Text.Get(TowerKey)),
            };
        if (state.SceneKind == GameSceneKind.Contest)
            return new Activity(Text.Get(ContestKey));
        if (state.SceneKind == GameSceneKind.Seminar)
        {
            var exam = screen is { Kind: GameScreenKind.Exam };
            var name = exam ? FormatText(screen?.SeminarName) : null;
            return new Activity(Text.Get("activity.seminar"), name);
        }
        if (state.SceneKind == GameSceneKind.Produce)
            return DescribeProduceProgress(state);

        return FromTitle(screen);
    }

    private static Activity? FromTitle(GameScreen? screen) =>
        FormatText(screen?.Title) is { } title ? new Activity(title) : null;

    private static string? GetProduceScenarioRankingTitle(ProduceScenario? scenario)
    {
        if (FormatText(scenario?.Name) is not { } name)
            return null;

        var key = scenario?.Kind is ProduceScenarioKind.NextIdolAudition or ProduceScenarioKind.HatsuboshiIdolFestival
            ? "activity.rankingNameMultiline" : "activity.rankingName";
        return TruncateText(Text.Format(key, new { name }));
    }

    private static Activity DescribeLivePhotography(GameState state)
    {
        var title = Text.Get("activity.livePhotography");
        if (state.Live is { } live)
            return DescribeLivePlayback(title, live);
        if (state.Screen?.LiveReady is { } ready)
            return DescribeLiveReady(title, ready);

        if (state.Screen is { Kind: GameScreenKind.LiveSongSelection } selection)
        {
            var characterName = FormatState(selection.NavigationCharacterName);
            return new Activity(title, characterName)
                .WithIdol(selection.NavigationCharacterId, characterName);
        }

        return new Activity(title);
    }

    private static Activity DescribeLiveReady(string details, LiveReadyDetails live) =>
        new Activity(details, FormatState(live.CharacterName, live.DisplayedTitle)).WithIdol(live.CharacterId, live.CharacterName);

    private static Activity DescribeLivePlayback(string details, LivePlayback live) =>
        new Activity(details, FormatState(live.CharacterName, live.DisplayedTitle))
        {
            Type = ActivityType.Watching,
            Playback = PlaybackProgress.FromLive(live),
        }.WithIdol(live.CharacterId, live.CharacterName);

    private static Activity DescribeMusicPlayer(MusicPlayerState? music)
    {
        if (music?.Playback is not { Status: MusicPlayerPlaybackStatus.Playing } playback ||
            (music.SelectedTrack is { } selected && selected.MusicId != playback.MusicId) ||
            FormatText(playback.DisplayedTitle) is not { } title)
            return new Activity(Text.Get("activity.music"));

        var credits = FormatText(playback.Credits);
        return new Activity(title, credits)
        {
            Type = ActivityType.Listening,
            Playback = PlaybackProgress.FromMusic(playback),
        };
    }

    private static Activity DescribeMediaMovie(MediaMoviePlayback movie)
    {
        var progress = PlaybackProgress.FromMediaMovie(movie);
        var isPlayingWithoutId = movie.Status == MediaMoviePlaybackStatus.Playing &&
            string.IsNullOrWhiteSpace(movie.Id) && string.IsNullOrWhiteSpace(movie.AssetId);
        if (progress is null && !isPlayingWithoutId && movie.Status is not (MediaMoviePlaybackStatus.Paused or MediaMoviePlaybackStatus.Ended))
            return new Activity(Text.Get("activity.media"));

        return new Activity(Text.Get("activity.media"), FormatText(movie.Title))
        {
            Type = ActivityType.Watching,
            Playback = progress,
        };
    }

    private static string? GetMenuSectionTitle(GameMenuSection? section) => section switch
    {
        GameMenuSection.Profile => Text.Get("activity.profile"),
        GameMenuSection.Friends => Text.Get("activity.friends"),
        GameMenuSection.BusinessCard => Text.Get("activity.businessCard"),
        GameMenuSection.Circle => Text.Get("activity.circle"),
        GameMenuSection.Achievements => Text.Get("activity.achievements"),
        GameMenuSection.Inventory => Text.Get("activity.inventory"),
        GameMenuSection.Shop => Text.Get("activity.shop"),
        GameMenuSection.PictureBook => Text.Get("activity.pictureBook"),
        GameMenuSection.Wardrobe => Text.Get("activity.wardrobe"),
        GameMenuSection.Photography => Text.Get("activity.photography"),
        GameMenuSection.PhotoAlbum => Text.Get("activity.photoAlbum"),
        GameMenuSection.Music => Text.Get("activity.music"),
        GameMenuSection.Roster => Text.Get("activity.roster"),
        GameMenuSection.Help => Text.Get("activity.help"),
        GameMenuSection.Settings => Text.Get("activity.settings"),
        _ => null,
    };

    private static Activity? DescribeRankingReplay(string? details, ExamReplayDetails replay) =>
        details is null ? null : new Activity(details, FormatState(replay.CharacterName, Text.Get("activity.replay")))
            .WithIdol(replay.CharacterId, replay.CharacterName);

    private static Activity? DescribeContestNavigation(GameScreen screen, GameScreenSection section) => section switch
    {
        GameScreenSection.ProducerRanking => DescribeProducerRanking(screen),
        GameScreenSection.Tower => DescribeTower(screen, isChallenging: false),
        GameScreenSection.Contest => new Activity(Text.Get(ContestKey)),
        GameScreenSection.Tops => DescribeTopsNavigation(screen),
        _ => null,
    };

    private static Activity? DescribeTopsNavigation(GameScreen screen)
    {
        if (FormatText(screen.TopsTitle) is not { } title)
            return null;
        var kind = ScreenCatalog.GetTopsPageKind(screen);
        var state = TopsScreenCatalog.IsPreparation(kind) ? Text.Get("activity.challengePreparation") :
            TopsScreenCatalog.HasPageTitle(kind) ? FormatText(screen.TopsPageTitle) : null;
        return new Activity(title, state);
    }

    private static Activity DescribeProducerRanking(GameScreen screen)
    {
        var (id, name) = screen switch
        {
            { ProducerRankingList: { CharacterName: not null } list } => (list.CharacterId, list.CharacterName),
            { ProducerRanking: { CharacterName: not null } ranking } => (ranking.CharacterId, ranking.CharacterName),
            _ => (screen.NavigationCharacterId, screen.NavigationCharacterName),
        };
        return new Activity(Text.Get(ProducerRankingKey), FormatState(name)).WithIdol(id, name);
    }

    private static Activity DescribeTower(GameScreen? screen, bool isChallenging)
    {
        var challenge = screen?.TowerChallenge;
        var (id, character) = screen switch
        {
            { TowerChallenge: { CharacterName: not null } current } => (current.CharacterId ?? current.IdolCard?.CharacterId, current.CharacterName),
            { TowerChallenge.IdolCard: { CharacterName: not null } card } => (card.CharacterId, card.CharacterName),
            { TowerStageRanking: { CharacterName: not null } ranking } => (ranking.CharacterId, ranking.CharacterName),
            { Tower: { CharacterName: not null } tower } => (tower.CharacterId, tower.CharacterName),
            { TowerResult.IdolCard: { CharacterName: not null } card } => (card.CharacterId, card.CharacterName),
            _ => (screen?.NavigationCharacterId, screen?.NavigationCharacterName),
        };
        var stage = isChallenging && challenge is { Floor: > 0 } ? Text.Format("activity.stage", new { count = challenge.Floor }) : null;
        return new Activity(Text.Get(TowerKey), FormatState(character, stage)).WithIdol(id, character);
    }

    private static Activity? DescribeTopsProgress(TopsProgress? progress, GameScreen? screen)
    {
        if (progress is null || FormatText(progress.Title) is not { } title)
            return null;
        var section = progress is { SectionNumber: > 0 } && FormatText(progress.SectionLabel) is { } label
            ? $"{label}{progress.SectionNumber}" : null;
        var phase = FormatText(progress.SectionTypeName);
        var sectionState = section is null ? null : phase is null ? section : $"{section} {phase}";
        var step = screen?.Kind == GameScreenKind.TopsResultAnnouncement ? Text.Get("activity.result") : sectionState;
        return new Activity(title, FormatState(progress.CharacterName, step))
            .WithIdol(progress.CharacterId, progress.CharacterName);
    }

    private static Activity DescribeProducePreparation(GameScreen screen)
    {
        var preparation = Text.Get("activity.producePreparation");
        var scenario = screen.ProduceSetup?.Scenario ?? screen.ProducePreparationScenario;
        var details = FormatProduceScenario(scenario);
        return details is null ? new Activity(preparation) : new Activity(details, preparation);
    }

    private static Activity? DescribeProduceProgress(GameState state)
    {
        var progress = state.Progress;
        var screen = state.Screen;
        var details = FormatProduceScenario(progress?.Scenario);
        if (details is null)
            return null;
        var character = FormatText(progress?.IdolCard?.CharacterName);
        var auditionName = FormatText(progress?.AuditionName);
        var clearedAudition = state.ClearedProduceAudition;
        var isEvaluation = IsProduceEvaluationScreen(screen);
        var awaitingScreen = screen?.Presenter is null or ScreenIds.ProduceScene or
            ScreenIds.ProduceWindow;
        var awaitingAuditionName = !isEvaluation && clearedAudition is null && auditionName is null &&
            IsProduceAuditionPending(screen?.Kind, progress?.CurrentAction);
        var upcomingAudition = progress?.NextAudition;
        var isBeforeAuditionStory = screen?.Presenter == ScreenIds.ScheduleStoryPlayerScreen &&
            progress?.Phase == ProducePhase.BeforeAuditionRefresh;
        var isSelectingNextStep = progress?.Phase == ProducePhase.SelectNextStep &&
            screen?.Kind is GameScreenKind.ProduceActionSelection or GameScreenKind.ProduceScheduleEvent;
        var awaitingActionSelection = upcomingAudition is { Remaining: 0 } && !isBeforeAuditionStory && !isSelectingNextStep;
        var countdown = awaitingActionSelection ? null : FormatProduceCountdown(upcomingAudition);
        var isInterval = screen?.Kind == GameScreenKind.ProduceInterval ||
            screen?.Presenter == ScreenIds.ScheduleStoryPlayerScreen && progress is
                { Scenario.Kind: ProduceScenarioKind.HatsuboshiIdolFestival, AuditionRound: 2,
                  Phase: ProducePhase.BeforeAuditionRefresh or ProducePhase.StepAction };
        var auditionStage = GetProduceAuditionStage(screen, progress);
        var outcome = screen?.Kind == GameScreenKind.HifAuditionResult && auditionName is not null &&
            auditionStage is { } resultStage
            ? new ProduceOutcome(auditionName, resultStage, "activity.result")
            : clearedAudition is { } completed && FormatText(completed.Name) is { } completedName
                ? new ProduceOutcome(completedName, completed.Kind, "activity.clear") : null;
        (string? Step, ProduceAuditionKind? Audition, ProduceAuditionKind? Countdown) display = screen?.Kind switch
        {
            _ when isInterval => (Text.Get("activity.interval"), null, null),
            _ when isEvaluation => (Text.Get("activity.evaluation"), null, null),
            _ when outcome is { } completedOutcome => (DescribeAuditionOutcome(completedOutcome), completedOutcome.Kind, null),
            GameScreenKind.HifAuditionResult => (null, auditionStage, null),
            _ when clearedAudition is { } cleared => (null, cleared.Kind, null),
            _ when awaitingScreen || awaitingAuditionName => (null, null, null),
            _ when auditionName is not null => (auditionName, auditionStage, null),
            _ => (countdown, null, countdown is null ? null : upcomingAudition?.Kind),
        };
        return new Activity(details, FormatState(character, display.Step))
        {
            ProduceAuditionStage = display.Audition,
            ProduceCountdownStage = display.Countdown,
            ProducePendingAuditionStage = isInterval ? upcomingAudition?.Kind :
                display.Countdown is not null && upcomingAudition is { Remaining: 0 } ? upcomingAudition.Kind : null,
            ProduceOutcome = outcome,
        }.WithIdol(progress?.IdolCard?.CharacterId ?? progress?.CharacterId, character);
    }

    internal static bool IsProduceEvaluationScreen(GameScreen? screen) =>
        screen?.Kind is GameScreenKind.ProduceEvaluation or GameScreenKind.ProduceResult;

    internal Activity WithProduceStep(ProduceProgress progress, string? step) => this with
    {
        State = FormatState(FormatText(progress.IdolCard?.CharacterName), step),
        ProduceAuditionStage = null,
        ProduceCountdownStage = null,
        ProducePendingAuditionStage = null,
        ProduceOutcome = null,
    };

    internal Activity WithProduceOutcome(ProduceProgress progress, ProduceOutcome outcome) =>
        WithProduceStep(progress, DescribeAuditionOutcome(outcome));

    private static ProduceAuditionKind? GetProduceAuditionStage(GameScreen? screen, ProduceProgress? progress)
    {
        var upcoming = progress?.NextAudition;
        if (screen?.Kind == GameScreenKind.ProduceAuditionSelection ||
            (screen?.Kind == GameScreenKind.ProduceAuditionStart && upcoming?.Remaining == 0))
            return upcoming?.Kind;

        var step = (ProduceAuditionKind?)progress?.StepType;
        return screen?.AuditionResult?.Kind ??
            (step is ProduceAuditionKind.Mid1 or ProduceAuditionKind.Mid2 or ProduceAuditionKind.Final ? step : upcoming?.Kind);
    }

    private static bool IsProduceAuditionPending(GameScreenKind? kind, ProduceAction? action) => kind switch
    {
        GameScreenKind.HifAuditionResult or GameScreenKind.ProduceInterval => false,
        GameScreenKind.ProduceAuditionSelection or GameScreenKind.ProduceAuditionStart or GameScreenKind.AuditionResult => true,
        _ => action is ProduceAction.AuditionMid1 or ProduceAction.AuditionMid2 or ProduceAction.AuditionFinal,
    };

    private static string DescribeAuditionOutcome(ProduceOutcome result) =>
        Text.Format("activity.outcome", new { name = result.Name, outcome = Text.Get(result.TextKey) });

    private static string? FormatProduceScenario(ProduceScenario? scenario)
    {
        if (FormatText(scenario?.Name) is not { } name)
            return null;
        var difficulty = FormatText(scenario?.DifficultyName);
        return difficulty is null ? name : TruncateText($"{name} {difficulty}");
    }

    private static string? FormatProduceCountdown(ProduceUpcomingAudition? audition)
    {
        if (audition is not { Remaining: >= 0 } || FormatText(audition.Name) is not { } name)
            return null;
        if (audition.Remaining == 0)
            return Text.Format("activity.auditionToday", new { name });

        var key = audition.Unit switch
        {
            ProduceCountdownUnit.Week => "activity.countdownWeeks",
            ProduceCountdownUnit.Day => "activity.countdownDays",
            _ => null,
        };
        return key is null ? null : Text.Format(key, new { name, count = audition.Remaining });
    }

    private static string? GetIdolSectionTitle(GameScreen? screen) => ScreenCatalog.GetIdolSection(screen) switch
    {
        GameScreenSection.ProduceDeck => Text.Get("activity.deck"),
        GameScreenSection.SkillCardSwitch => Text.Get("activity.cardSwitch"),
        GameScreenSection.SkillCardSkin => Text.Get("activity.cardSkin"),
        GameScreenSection.Memory => Text.Get("activity.memory"),
        GameScreenSection.SupportCard => Text.Get("activity.supportCard"),
        GameScreenSection.IdolTraining => Text.Get("activity.idolTraining"),
        _ => null,
    };

    private static string? GetStorySectionKey(GameScreenSection? section) => section switch
    {
        GameScreenSection.MainStory => MainStoryKey,
        GameScreenSection.IdolStory => IdolStoryKey,
        GameScreenSection.SupportStory => SupportStoryKey,
        GameScreenSection.EventStory => EventStoryKey,
        _ => null,
    };

    private static Activity? DescribeStoryFromSection(GameScreen screen, StoryPlayback story)
    {
        if (FormatText(screen.TopsTitle) is { } topsTitle)
            return new Activity(topsTitle, FormatText(story.Title));

        if (story.Kind == StoryKind.Main)
            return new Activity(Text.Get(MainStoryKey), FormatState(story.Title))
            {
                Type = ActivityType.Watching,
                Playback = PlaybackProgress.FromStory(story),
            };

        var section = GetStorySectionKey(ScreenCatalog.GetSection(screen.PreviousPresenter)) ?? GetStorySectionKey(ScreenCatalog.GetStorySection(screen)) ?? (story switch
        {
            { SupportCard: not null } => SupportStoryKey,
            { EventTitle.Length: > 0 } or { Kind: StoryKind.StoryEvent } => EventStoryKey,
            { Kind: StoryKind.Dearness } => IdolStoryKey,
            _ when screen.IdolStory is not null => IdolStoryKey,
            _ => null,
        });
        return section switch
        {
            IdolStoryKey => DescribeIdolStory(screen.IdolStory, story),
            SupportStoryKey => new Activity(Text.Get(section), FormatState(story.SupportCard?.CardName, story.Title)),
            EventStoryKey => new Activity(Text.Get(section), FormatState(story.EventTitle, story.Title)),
            _ => null,
        };
    }

    private static Activity DescribeIdolStory(IdolStorySelection? selection, StoryPlayback story)
    {
        var (id, name) = selection is { CharacterName: not null }
            ? (selection.CharacterId, selection.CharacterName) : (story.CharacterId, story.CharacterName);
        return new Activity(Text.Get(IdolStoryKey), FormatState(name, story.Title)).WithIdol(id, name);
    }

    private Activity WithIdol(string? id, string? name) =>
        id is not null && IdolIdsWithImage.Contains(id) && FormatText(name) is not null
            ? this with { SmallImageKey = $"small_image-{id}" } : this;

    private static string? FormatState(params string?[] parts)
    {
        var text = string.Join(Text.Get("activity.stateParts"), parts.Select(RemoveDisplayMarkup).Where(part => !string.IsNullOrWhiteSpace(part))).Trim();
        return text.Length == 0 ? null : TruncateText(text);
    }

    private static string? FormatText(string? value)
    {
        var text = RemoveDisplayMarkup(value)?.Trim();
        return string.IsNullOrEmpty(text) ? null : TruncateText(text);
    }

    private static string? RemoveDisplayMarkup(string? text)
    {
        text = text?.Replace(@"\n", " ", StringComparison.Ordinal);
        return text?.Contains('<') == true ? DisplayMarkup().Replace(text, string.Empty) : text;
    }

    [GeneratedRegex(@"</?nobr>|</size>|<size=[+-]?[0-9]+(?:\.[0-9]+)?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DisplayMarkup();

    private static string TruncateText(string text)
    {
        if (text.Length <= MaxTextLength)
            return text;

        var end = MaxTextLength - 1;
        if (char.IsHighSurrogate(text[end - 1]))
            end--;

        return text[..end] + "…";
    }
}
