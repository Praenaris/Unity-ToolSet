#if UNITY_EDITOR && ENABLE_UNIBUILDER


using DragonResonance.Logging;
using System.Collections.Generic;
using System.Linq;
using System;
using UnityEditor.Build.Profile;
using UnityEditor;
using UnityEngine;


namespace Praenaris.UniBuilder
{
	[InitializeOnLoad]
	public static class UniBuilderPipeline
	{
		private const string StateKey = "Praenaris.UniBuilder.Pipeline";

		private static PipelineState _state = null;


		#region Constructors

			static UniBuilderPipeline()
			{
				string json = SessionState.GetString(StateKey, string.Empty);
				if (!string.IsNullOrEmpty(json)) {
					_state = JsonUtility.FromJson<PipelineState>(json);
					EditorApplication.update += OnEditorUpdate;
				}
			}

		#endregion


		#region Events

			private static void OnEditorUpdate()
			{
				if (_state == null) {
					EditorApplication.update -= OnEditorUpdate;
					return;
				}
				if (EditorApplication.isCompiling || EditorApplication.isUpdating) {
					_state.WaitStartTime = EditorApplication.timeSinceStartup;
					return;
				}
				if (_state.IsWaiting && ((EditorApplication.timeSinceStartup - _state.WaitStartTime) < _state.WaitSeconds))
					return;

				try {
					switch (_state.Stage) {
						case Stage.Activating: Activate(); break;
						case Stage.Saving: Save(); break;
						case Stage.Building: Build(); break;
						case Stage.Restoring: Restore(); break;
						case Stage.Finishing: Finish(); break;
					}
				}
				catch (Exception exception) {
					Log.Exception(exception, $"Pipeline stopped by an exception while {_state.Stage}");
					if (_state.Stage < Stage.Restoring)
						Advance(Stage.Restoring, false);
					else
						Clear();	// Nothing left to retry
				}
				Persist();
			}

		#endregion


		#region Publics

			public static void Start(IEnumerable<(string Guid, string Name, string OutputPath)> profiles, bool stopOnFailure, float waitSeconds)
			{
				if (IsRunning) {
					Log.Warning("The pipeline is already running");
					return;
				}
				if (EditorApplication.isPlayingOrWillChangePlaymode) {
					Log.Error("Exit Play Mode before building");
					return;
				}

				BuildProfile activeProfile = BuildProfile.GetActiveBuildProfile();
				_state = new PipelineState() {
					Profiles = profiles.Select(profile => new QueuedProfile() { Guid = profile.Guid, Name = profile.Name, OutputPath = profile.OutputPath }).ToList(),
					StopOnFailure = stopOnFailure,
					WaitSeconds = waitSeconds,
					OriginalProfileGuid = ((activeProfile != null) ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(activeProfile)) : string.Empty),
					OriginalTarget = EditorUserBuildSettings.activeBuildTarget,
				};
				Advance(Stage.Activating, false);
				Persist();
				Log.Emphasis($"Building the pipeline, {_state.Profiles.Count} profiles ...");

				EditorApplication.update -= OnEditorUpdate;
				EditorApplication.update += OnEditorUpdate;
			}

			public static void Cancel()
			{
				if (!IsRunning || (_state.Stage >= Stage.Restoring)) return;

				Log.Warning($"Pipeline cancelled, {_state.BuiltCount} of {_state.Profiles.Count} profiles built");
				Advance(Stage.Restoring, false);
				Persist();
			}

		#endregion


		#region Privates - Stages

			private static void Activate()
			{
				if (_state.Current >= _state.Profiles.Count) {
					Advance(Stage.Restoring, false);
					return;
				}

				QueuedProfile queued = _state.Profiles[_state.Current];
				BuildProfile profile = LoadProfile(queued.Guid);
				if (profile == null) {
					Fail($"{queued.Name} not built, its build profile is gone");
					return;
				}
				if (BuildProfile.GetActiveBuildProfile() == profile) {
					Advance(Stage.Building, true);	// Already active, it only waits a bit
					return;
				}

				Log.Info($"Activating {profile.name} ...", profile);
				Advance(Stage.Saving, true);
				Persist();	// Before switching, since it reloads the domain
				BuildProfile.SetActiveBuildProfile(profile);
				if (BuildProfile.GetActiveBuildProfile() != profile)
					Fail($"{profile.name} not built, it couldn't be activated (is its platform module installed?)", profile);
			}

			private static void Save()
			{
				if (EditorUtility.scriptCompilationFailed) {
					Fail($"{_state.Profiles[_state.Current].Name} not built, the scripts don't compile for it");
					return;
				}

				AssetDatabase.SaveAssets();
				Advance(Stage.Building, true);
			}

			private static void Build()
			{
				QueuedProfile queued = _state.Profiles[_state.Current];
				BuildProfile profile = LoadProfile(queued.Guid);
				if (profile == null) {
					Fail($"{queued.Name} not built, its build profile is gone");
					return;
				}
				if (EditorUtility.scriptCompilationFailed) {
					Fail($"{queued.Name} not built, the scripts don't compile for it", profile);
					return;
				}

				if (UniBuilderPipelineWindow.Build(new UniBuilderPipelineWindow.ProfileInfo(queued.Guid, profile), queued.OutputPath))
					Next(true);
				else
					Fail(null);	// The build already logged why
			}

			private static void Restore()
			{
				Advance(Stage.Finishing, true);
				Persist();	// Before switching, since it reloads the domain

				BuildProfile originalProfile = LoadProfile(_state.OriginalProfileGuid);
				if (originalProfile != null) {
					if (BuildProfile.GetActiveBuildProfile() != originalProfile) {
						Log.Info($"Activating {originalProfile.name} back ...", originalProfile);
						BuildProfile.SetActiveBuildProfile(originalProfile);
					}
					return;
				}

				if (BuildProfile.GetActiveBuildProfile() != null) {
					Log.Info($"Activating the {_state.OriginalTarget} platform back ...");
					BuildProfile.SetActiveBuildProfile(null);	// The active target's platform profile
				}
				if (EditorUserBuildSettings.activeBuildTarget != _state.OriginalTarget)
					EditorUserBuildSettings.SwitchActiveBuildTarget(BuildPipeline.GetBuildTargetGroup(_state.OriginalTarget), _state.OriginalTarget);
			}

			private static void Finish()
			{
				Log.Emphasis($"Pipeline finished, {_state.BuiltCount} of {_state.Profiles.Count} profiles built");
				Clear();
			}

		#endregion


		#region Privates - State

			private static void Fail(string reason, UnityEngine.Object context = null)
			{
				QueuedProfile queued = _state.Profiles[_state.Current];
				if (reason != null)
					Log.Error(reason, context);
				BuildProfile profile = LoadProfile(queued.Guid);
				if (profile != null)
					UniBuilderPipelineWindow.RecordBuild(new UniBuilderPipelineWindow.ProfileInfo(queued.Guid, profile), false);

				if (_state.StopOnFailure) {
					Log.Error($"Pipeline stopped at {queued.Name}, {_state.BuiltCount} of {_state.Profiles.Count} profiles built");
					Advance(Stage.Restoring, false);
				}
				else
					Next(false);
			}

			private static void Next(bool isBuilt)
			{
				if (isBuilt)
					_state.BuiltCount++;
				_state.Current++;
				Advance(Stage.Activating, false);
			}

			private static void Advance(Stage stage, bool isWaiting)
			{
				_state.Stage = stage;
				_state.IsWaiting = isWaiting;
				_state.WaitStartTime = EditorApplication.timeSinceStartup;
			}

			private static void Persist()
			{
				if (_state != null)
					SessionState.SetString(StateKey, JsonUtility.ToJson(_state));
			}

			private static void Clear()
			{
				_state = null;
				SessionState.EraseString(StateKey);
				EditorApplication.update -= OnEditorUpdate;
			}

			private static BuildProfile LoadProfile(string guid) => (string.IsNullOrEmpty(guid)
				? null
				: AssetDatabase.LoadAssetAtPath<BuildProfile>(AssetDatabase.GUIDToAssetPath(guid)));

		#endregion


		#region Properties

			public static bool IsRunning => (_state != null);

			public static string Status
			{
				get {
					if (_state == null) return string.Empty;
					if (_state.Stage >= Stage.Restoring) return "Switching back to the starting profile ...";

					string profileName = ((_state.Current < _state.Profiles.Count) ? _state.Profiles[_state.Current].Name : string.Empty);
					string doing = _state.Stage switch {
						Stage.Activating => "activating",
						Stage.Saving => "waiting for the switch, then saving",
						Stage.Building => "waiting, then building",
						_ => string.Empty,
					};
					return $"{(_state.Current + 1)} of {_state.Profiles.Count}, {profileName}: {doing} ...";
				}
			}

		#endregion
	}
}


#endif


/*                                                                                                                */
/*       `7MM"""Mq.`7MM"""Mq.       db     `7MM"""YMM  `7MN.   `7MF'     db     `7MM"""Mq. `7MMF' .M"""bgd        */
/*         MM   `MM. MM   `MM.     ;MM:      MM    `7    MMN.    M      ;MM:      MM   `MM.  MM  ,MI    "Y        */
/*         MM   ,M9  MM   ,M9     ,V^MM.     MM   d      M YMb   M     ,V^MM.     MM   ,M9   MM  `MMb.            */
/*         MMmmdM9   MMmmdM9     ,M  `MM     MMmmMM      M  `MN. M    ,M  `MM     MMmmdM9    MM    `YMMNq.        */
/*         MM        MM  YM.     AbmmmqMA    MM   Y  ,   M   `MM.M    AbmmmqMA    MM  YM.    MM  .     `MM        */
/*         MM        MM   `Mb.  A'     VML   MM     ,M   M     YMM   A'     VML   MM   `Mb.  MM  Mb     dM        */
/*       .JMML.    .JMML. .JMM.AMA.   .AMMA.JMMmmmmMMM .JML.    YM .AMA.   .AMMA.JMML. .JMM.JMML.P"Ybmmd"         */
/*                                                                                                                */
/*                 Licensed under the Apache License, Version 2.0.  See LICENSE.md for more info.                 */
/*                                     Copyright © 2026. All rights reserved.                                     */
/*                                                                                                                */