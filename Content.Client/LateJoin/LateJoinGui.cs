using System.Linq;
using System.Numerics;
using Content.Client.CrewManifest;
using Content.Client.GameTicking.Managers;
using Content.Client.Lobby;
using Content.Client._Chechnya.Officer;
using Content.Client._Stalker.Chechnya;
using Content.Shared._Stalker.Chechnya;
using Content.Client.UserInterface.Controls;
using Content.Client.Players.PlayTimeTracking;
using Content.Shared.CCVar;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.StatusIcon;
using Robust.Client.Console;
using Robust.Client.GameObjects;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using static Robust.Client.UserInterface.Controls.BoxContainer;

namespace Content.Client.LateJoin
{
    public sealed class LateJoinGui : DefaultWindow
    {
        [Dependency] private readonly IPrototypeManager _prototypeManager = default!;
        [Dependency] private readonly IClientConsoleHost _consoleHost = default!;
        [Dependency] private readonly IConfigurationManager _configManager = default!;
        [Dependency] private readonly IEntitySystemManager _entitySystem = default!;
        [Dependency] private readonly JobRequirementsManager _jobRequirements = default!;
        [Dependency] private readonly IClientPreferencesManager _preferencesManager = default!;
        [Dependency] private readonly ILogManager _logManager = default!;

        public event Action<(NetEntity, string)> SelectedId;

        private readonly ClientGameTicker _gameTicker;
        private readonly SpriteSystem _sprites;
        private readonly CrewManifestSystem _crewManifest;
        private readonly ISawmill _sawmill;

        private readonly Dictionary<NetEntity, Dictionary<string, List<JobButton>>> _jobButtons = new();
        private readonly Dictionary<NetEntity, Dictionary<string, BoxContainer>> _jobCategories = new();
        private readonly List<ScrollContainer> _jobLists = new();

        private readonly Control _base;

        public LateJoinGui()
        {
            MinSize = SetSize = new Vector2(360, 560);
            IoCManager.InjectDependencies(this);
            _sprites = _entitySystem.GetEntitySystem<SpriteSystem>();
            _crewManifest = _entitySystem.GetEntitySystem<CrewManifestSystem>();
            _gameTicker = _entitySystem.GetEntitySystem<ClientGameTicker>();
            _sawmill = _logManager.GetSawmill("latejoin.panel");

            Title = Loc.GetString("late-join-gui-title");

            _base = new BoxContainer()
            {
                Orientation = LayoutOrientation.Vertical,
                VerticalExpand = true,
            };

            ContentsContainer.AddChild(_base);

            _jobRequirements.Updated += RebuildUI;
            RebuildUI();

            SelectedId += x =>
            {
                var (station, jobId) = x;
                HandleJobSelected(station, jobId);
            };

            _gameTicker.LobbyJobsAvailableUpdated += JobsAvailableUpdated;

            var teamSys = _entitySystem.GetEntitySystem<ChechnyaTeamClientSystem>();
            teamSys.TeamChanged += OnTeamUpdated;
            teamSys.CountsChanged += OnTeamCountsUpdated;

            if (_entitySystem.TryGetEntitySystem<ChechnyaRallyClientSystem>(out var rallySys))
            {
                rallySys.RequestRallies();
            }
        }

        private void HandleJobSelected(NetEntity station, string jobId)
        {
            if (jobId is "ChechnyaRFOfficer" or "ChechnyaCRIOfficer")
            {
                ShowOfficerConfirmDialog(() => ProceedToSpawnSelection(station, jobId));
                return;
            }

            ProceedToSpawnSelection(station, jobId);
        }

        private void ShowOfficerConfirmDialog(Action onConfirm)
        {
            var win = new DefaultWindow
            {
                Title = "Подтверждение роли командира",
                MinSize = new Vector2(400, 160),
                SetSize = new Vector2(400, 160),
            };

            var root = new BoxContainer
            {
                Orientation = LayoutOrientation.Vertical,
                Margin = new Thickness(12, 10, 12, 10),
                SeparationOverride = 14,
            };

            root.AddChild(new Label
            {
                Text = "Вы заходите за важную роль.\nВы понимаете, что должны выступать в роли командира?",
                Align = Label.AlignMode.Center,
            });

            var row = new BoxContainer
            {
                Orientation = LayoutOrientation.Horizontal,
                HorizontalAlignment = HAlignment.Center,
                SeparationOverride = 16,
            };

            var yesBtn = new Button { Text = "Да", MinWidth = 110, MinHeight = 36 };
            yesBtn.OnPressed += _ =>
            {
                win.Close();
                onConfirm();
            };

            var noBtn = new Button { Text = "Нет", MinWidth = 110, MinHeight = 36 };
            noBtn.OnPressed += _ => win.Close();

            row.AddChild(yesBtn);
            row.AddChild(noBtn);
            root.AddChild(row);
            win.Contents.AddChild(root);
            win.OpenCentered();
        }

        private void ProceedToSpawnSelection(NetEntity station, string jobId)
        {
            if (!_entitySystem.TryGetEntitySystem<ChechnyaRallyClientSystem>(out var rallySys) ||
                rallySys.Rallies.Count == 0)
            {
                FinishJoin(station, jobId, null);
                return;
            }

            var win = new DefaultWindow
            {
                Title = "Выбор точки возрождения",
                MinSize = new Vector2(360, 260),
                SetSize = new Vector2(360, 260),
            };

            var root = new BoxContainer
            {
                Orientation = LayoutOrientation.Vertical,
                Margin = new Thickness(12, 10, 12, 10),
                SeparationOverride = 8,
            };

            root.AddChild(new Label
            {
                Text = "Выберите место появления:",
                StyleClasses = { "LabelHeadingBigger" },
                Align = Label.AlignMode.Center
            });

            var baseBtn = new Button
            {
                Text = "Главная база",
                MinHeight = 38,
                HorizontalExpand = true,
            };
            baseBtn.OnPressed += _ =>
            {
                win.Close();
                FinishJoin(station, jobId, null);
            };
            root.AddChild(baseBtn);

            foreach (var rally in rallySys.Rallies)
            {
                var r = rally;
                var btn = new Button
                {
                    Text = r.BlockedByEnemy ? $"{r.Label} (враг рядом — заблокировано)" : r.Label,
                    Disabled = r.BlockedByEnemy,
                    MinHeight = 38,
                    HorizontalExpand = true,
                };
                btn.OnPressed += _ =>
                {
                    win.Close();
                    FinishJoin(station, jobId, r.Entity);
                };
                root.AddChild(btn);
            }

            win.Contents.AddChild(root);
            win.OpenCentered();
        }

        private void FinishJoin(NetEntity station, string jobId, NetEntity? rallyEntity)
        {
            _sawmill.Info($"Late joining as ID: {jobId}");
            var cmd = rallyEntity != null
                ? $"joingame {CommandParsing.Escape(jobId)} {station} {rallyEntity.Value}"
                : $"joingame {CommandParsing.Escape(jobId)} {station}";
            _consoleHost.ExecuteCommand(cmd);
            Close();
        }

        private void OnTeamUpdated(ChechnyaTeam _)
        {
            RebuildUI();
        }

        private void OnTeamCountsUpdated(int _, int __)
        {
            RebuildUI();
        }

        private void RebuildUI()
        {
            _base.RemoveAllChildren();
            _jobLists.Clear();
            _jobButtons.Clear();
            _jobCategories.Clear();

            var teamSys = _entitySystem.GetEntitySystem<ChechnyaTeamClientSystem>();
            var currentTeam = teamSys.CurrentTeam;

            if (currentTeam == ChechnyaTeam.None)
            {
                var selectContainer = new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    Margin = new Thickness(6, 6, 6, 12),
                    SeparationOverride = 8,
                };

                selectContainer.AddChild(new Label
                {
                    Text = "ВЫБЕРИТЕ СТОРОНУ:",
                    StyleClasses = { "LabelHeadingBigger" },
                    Align = Label.AlignMode.Center
                });

                var btnRow = new BoxContainer
                {
                    Orientation = LayoutOrientation.Horizontal,
                    HorizontalAlignment = HAlignment.Center,
                    SeparationOverride = 14
                };

                var rfCol = new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    HorizontalAlignment = HAlignment.Center,
                    SeparationOverride = 4
                };
                rfCol.AddChild(new Label
                {
                    Text = $"Игроков: {teamSys.RfCount}",
                    StyleClasses = { "LabelSecondaryColor" },
                    Align = Label.AlignMode.Center
                });

                var rfBtn = new Button
                {
                    Text = "ВС РФ",
                    MinWidth = 130,
                    MinHeight = 42,
                    Disabled = teamSys.IsTeamBlocked(ChechnyaTeam.RF)
                };
                rfBtn.OnPressed += _ =>
                {
                    teamSys.SelectTeam(ChechnyaTeam.RF);
                };
                rfCol.AddChild(rfBtn);

                var criCol = new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    HorizontalAlignment = HAlignment.Center,
                    SeparationOverride = 4
                };
                criCol.AddChild(new Label
                {
                    Text = $"Игроков: {teamSys.CriCount}",
                    StyleClasses = { "LabelSecondaryColor" },
                    Align = Label.AlignMode.Center
                });

                var criBtn = new Button
                {
                    Text = "ВС ЧРИ",
                    MinWidth = 130,
                    MinHeight = 42,
                    Disabled = teamSys.IsTeamBlocked(ChechnyaTeam.CRI)
                };
                criBtn.OnPressed += _ =>
                {
                    teamSys.SelectTeam(ChechnyaTeam.CRI);
                };
                criCol.AddChild(criBtn);

                btnRow.AddChild(rfCol);
                btnRow.AddChild(criCol);
                selectContainer.AddChild(btnRow);

                selectContainer.AddChild(new Label
                {
                    Text = "Выберите команду, чтобы отобразить доступные роли",
                    StyleClasses = { "LabelSecondaryColor" },
                    Align = Label.AlignMode.Center
                });

                _base.AddChild(selectContainer);
            }
            else
            {
                var teamBadge = new PanelContainer
                {
                    Margin = new Thickness(6, 4, 6, 8),
                    Children =
                    {
                        new Label
                        {
                            Text = $"Сторона: {(currentTeam == ChechnyaTeam.RF ? "ВС РФ" : "ВС ЧРИ")} (только роли вашей команды)",
                            Align = Label.AlignMode.Center,
                            Margin = new Thickness(8, 6, 8, 6),
                            FontColorOverride = currentTeam == ChechnyaTeam.RF ? Color.FromHex("#5B9BD5") : Color.FromHex("#70AD47")
                        }
                    }
                };
                _base.AddChild(teamBadge);
            }

            if (!_gameTicker.DisallowedLateJoin && _gameTicker.StationNames.Count == 0)
                _sawmill.Warning("No stations exist, nothing to display in late-join GUI");

            foreach (var (id, name) in _gameTicker.StationNames)
            {
                var jobList = new BoxContainer
                {
                    Orientation = LayoutOrientation.Vertical,
                    Margin = new Thickness(0, 0, 5f, 0),
                };

                var collapseButton = new ContainerButton()
                {
                    HorizontalAlignment = HAlignment.Right,
                    ToggleMode = true,
                    Children =
                    {
                        new TextureRect
                        {
                            StyleClasses = { OptionButton.StyleClassOptionTriangle },
                            Margin = new Thickness(8, 0),
                            HorizontalAlignment = HAlignment.Center,
                            VerticalAlignment = VAlignment.Center,
                        }
                    }
                };

                _base.AddChild(new StripeBack()
                {
                    Children =
                    {
                        new PanelContainer()
                        {
                            Children =
                            {
                                new Label()
                                {
                                    StyleClasses = { "LabelBig" },
                                    Text = name,
                                    Align = Label.AlignMode.Center,
                                },
                                collapseButton
                            }
                        }
                    }
                });

                if (_configManager.GetCVar(CCVars.CrewManifestWithoutEntity))
                {
                    var crewManifestButton = new Button()
                    {
                        Text = Loc.GetString("crew-manifest-button-label")
                    };
                    crewManifestButton.OnPressed += _ => _crewManifest.RequestCrewManifest(id);

                    _base.AddChild(crewManifestButton);
                }

                var jobListScroll = new ScrollContainer()
                {
                    VerticalExpand = true,
                    Children = { jobList },
                    Visible = false,
                };

                if (_jobLists.Count == 0)
                    jobListScroll.Visible = true;

                _jobLists.Add(jobListScroll);

                _base.AddChild(jobListScroll);

                collapseButton.OnToggled += _ =>
                {
                    foreach (var section in _jobLists)
                    {
                        section.Visible = false;
                    }
                    jobListScroll.Visible = true;
                };

                var firstCategory = true;
                var departments = _prototypeManager.EnumeratePrototypes<DepartmentPrototype>().ToArray();
                Array.Sort(departments, DepartmentUIComparer.Instance);

                _jobButtons[id] = new Dictionary<string, List<JobButton>>();

                foreach (var department in departments)
                {
                    if (currentTeam == ChechnyaTeam.RF && department.ID != "StalkerRF")
                        continue;
                    if (currentTeam == ChechnyaTeam.CRI && department.ID != "StalkerCRI")
                        continue;
                    if (currentTeam == ChechnyaTeam.None && (department.ID == "StalkerRF" || department.ID == "StalkerCRI"))
                        continue;

                    var departmentName = Loc.GetString(department.Name);
                    _jobCategories[id] = new Dictionary<string, BoxContainer>();
                    var stationAvailable = _gameTicker.JobsAvailable[id];
                    var jobsAvailable = new List<JobPrototype>();

                    foreach (var jobId in department.Roles)
                    {
                        if (!stationAvailable.ContainsKey(jobId))
                            continue;

                        jobsAvailable.Add(_prototypeManager.Index<JobPrototype>(jobId));
                    }

                    jobsAvailable.Sort(JobUIComparer.Instance);

                    // Do not display departments with no jobs available.
                    if (jobsAvailable.Count == 0)
                        continue;

                    var category = new BoxContainer
                    {
                        Orientation = LayoutOrientation.Vertical,
                        Name = department.ID,
                        ToolTip = Loc.GetString("late-join-gui-jobs-amount-in-department-tooltip",
                            ("departmentName", departmentName))
                    };

                    if (firstCategory)
                    {
                        firstCategory = false;
                    }
                    else
                    {
                        category.AddChild(new Control
                        {
                            MinSize = new Vector2(0, 23),
                        });
                    }

                    category.AddChild(new PanelContainer
                    {
                        Children =
                        {
                            new Label
                            {
                                StyleClasses = { "LabelBig" },
                                Text = Loc.GetString("late-join-gui-department-jobs-label", ("departmentName", departmentName))
                            }
                        }
                    });

                    _jobCategories[id][department.ID] = category;
                    jobList.AddChild(category);

                    foreach (var prototype in jobsAvailable)
                    {
                        var value = stationAvailable[prototype.ID];

                        var jobLabel = new Label
                        {
                            Margin = new Thickness(5f, 0, 0, 0)
                        };

                        var jobButton = new JobButton(jobLabel, prototype.ID, prototype.LocalizedName, value);

                        var jobSelector = new BoxContainer
                        {
                            Orientation = LayoutOrientation.Horizontal,
                            HorizontalExpand = true
                        };

                        var icon = new TextureRect
                        {
                            TextureScale = new Vector2(2, 2),
                            VerticalAlignment = VAlignment.Center
                        };

                        var jobIcon = _prototypeManager.Index(prototype.Icon);
                        icon.Texture = _sprites.Frame0(jobIcon.Icon);
                        jobSelector.AddChild(icon);

                        jobSelector.AddChild(jobLabel);
                        jobButton.AddChild(jobSelector);
                        category.AddChild(jobButton);

                        jobButton.OnPressed += _ => SelectedId.Invoke((id, jobButton.JobId));

                        if (!_jobRequirements.IsAllowed(prototype, (HumanoidCharacterProfile?)_preferencesManager.Preferences?.SelectedCharacter, out var reason))
                        {
                            jobButton.Disabled = true;

                            if (!reason.IsEmpty)
                            {
                                var tooltip = new Tooltip();
                                tooltip.SetMessage(reason);
                                jobButton.TooltipSupplier = _ => tooltip;
                            }

                            jobSelector.AddChild(new TextureRect
                            {
                                TextureScale = new Vector2(0.4f, 0.4f),
                                Stretch = TextureRect.StretchMode.KeepCentered,
                                Texture = _sprites.Frame0(new SpriteSpecifier.Texture(new ("/Textures/Interface/Nano/lock.svg.192dpi.png"))),
                                HorizontalExpand = true,
                                HorizontalAlignment = HAlignment.Right,
                            });
                        }
                        else if (value == 0)
                        {
                            jobButton.Disabled = true;
                        }

                        if (!_jobButtons[id].ContainsKey(prototype.ID))
                        {
                            _jobButtons[id][prototype.ID] = new List<JobButton>();
                        }

                        _jobButtons[id][prototype.ID].Add(jobButton);
                    }
                }
            }
        }

        private void JobsAvailableUpdated(IReadOnlyDictionary<NetEntity, Dictionary<ProtoId<JobPrototype>, int?>> updatedJobs)
        {
            foreach (var stationEntries in updatedJobs)
            {
                if (_jobButtons.ContainsKey(stationEntries.Key))
                {
                    var jobsAvailable = stationEntries.Value;

                    var existingJobEntries = _jobButtons[stationEntries.Key];
                    foreach (var existingJobEntry in existingJobEntries)
                    {
                        if (jobsAvailable.ContainsKey(existingJobEntry.Key))
                        {
                            var updatedJobValue = jobsAvailable[existingJobEntry.Key];
                            foreach (var matchingJobButton in existingJobEntry.Value)
                            {
                                if (matchingJobButton.Amount != updatedJobValue)
                                {
                                    matchingJobButton.RefreshLabel(updatedJobValue);
                                    matchingJobButton.Disabled |= matchingJobButton.Amount == 0;
                                }
                            }
                        }
                    }
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                _jobRequirements.Updated -= RebuildUI;
                _gameTicker.LobbyJobsAvailableUpdated -= JobsAvailableUpdated;
                if (_entitySystem.TryGetEntitySystem<ChechnyaTeamClientSystem>(out var teamSys))
                {
                    teamSys.TeamChanged -= OnTeamUpdated;
                    teamSys.CountsChanged -= OnTeamCountsUpdated;
                }
                _jobButtons.Clear();
                _jobCategories.Clear();
            }
        }
    }

    sealed class JobButton : ContainerButton
    {
        public Label JobLabel { get; }
        public string JobId { get; }
        public string JobLocalisedName { get; }
        public int? Amount { get; private set; }
        private bool _initialised = false;

        public JobButton(Label jobLabel, ProtoId<JobPrototype> jobId, string jobLocalisedName, int? amount)
        {
            JobLabel = jobLabel;
            JobId = jobId;
            JobLocalisedName = jobLocalisedName;
            RefreshLabel(amount);
            AddStyleClass(StyleClassButton);
            _initialised = true;
        }

        public void RefreshLabel(int? amount)
        {
            if (Amount == amount && _initialised)
            {
                return;
            }
            Amount = amount;

            JobLabel.Text = Amount != null ?
                Loc.GetString("late-join-gui-job-slot-capped", ("jobName", JobLocalisedName), ("amount", Amount)) :
                Loc.GetString("late-join-gui-job-slot-uncapped", ("jobName", JobLocalisedName));
        }
    }
}
