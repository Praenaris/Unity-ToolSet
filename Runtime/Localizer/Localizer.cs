#if ENABLE_LOCALIZER


using DragonResonance.Databases;
using DragonResonance.Extensions;
using DragonResonance.Logging;
using Praenaris.Extensions;
using Praenaris.Tools;
using Praenaris;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Text;
using System.Threading.Tasks;
using System.Threading;
using System;
using UnityEngine.Scripting;
using UnityEngine;


namespace DragonResonance.Localizer
{
	[Preserve]
	public class Localizer : ASubsystem<Localizer, LocalizerSettings>
	{
		private static SystemLanguage _currentLanguage = SystemLanguage.Unknown;
		private static readonly HeaderedSheet<string> _dataSheet = new();

		public static event Action OnLanguageChange = null;


		#region Events

			[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
		#if (UNITY_EDITOR && ENABLE_UNITYWEBREQUEST)
			private static void Initialize() => Startup(onStarting: Start, onStarted: UpdateOnlineData);
		#else
			private static void Initialize() => Startup(onStarting: Start);
		#endif

			private static async Task Start()
			{
				await LoadLocalData();
				if (_currentLanguage == SystemLanguage.Unknown)	// Unless it was changed while starting
					_currentLanguage = FirstPreferredLanguage(_currentLanguage);
				OnLanguageChange?.Invoke();
			}

		#endregion


		#region Publics

			public static void ChangeLanguage(SystemLanguage language)
			{
				Log.Emphasis($"Language changed to {language}");
				_currentLanguage = language;
				if (!_starting.Task.IsCompleted) return;	// Otherwise it runs against empty data
				OnLanguageChange?.Invoke();
			}

			public static void Subscribe(Action handler, bool refreshLocalization = false)
			{
				OnLanguageChange += handler;
				if (!_starting.Task.IsCompleted) return;	// Otherwise it runs against empty data
				if (refreshLocalization)
					OnLanguageChange?.Invoke();
				else
					handler.Invoke();
			}

			public static void Unsubscribe(Action handler, bool refreshLocalization = false)
			{
				OnLanguageChange -= handler;
				if (!_starting.Task.IsCompleted) return;	// Otherwise it runs against empty data
				if (refreshLocalization)
					OnLanguageChange?.Invoke();
			}


			public static void Localize(string template, Action<string> handler) => Localize(template, _currentLanguage, handler);
			public static void Localize(string template, SystemLanguage language, Action<string> handler) => handler.Invoke(Localize(template, _settings.GetLanguageHeadingName(language)));
			public static void Localize(string template, string languageName, Action<string> handler) => handler.Invoke(Localize(template, languageName));
			public static string Localize(string template) => Localize(template, _currentLanguage);
			public static string Localize(string template, SystemLanguage language) => Localize(template, _settings.GetLanguageHeadingName(language));
			public static string Localize(string template, string languageName)
			{
				foreach (string key in GetKeys(template)) {

					// Simple keys
					if (_dataSheet.TryGet(languageName, key, out string simpleValue) && !string.IsNullOrWhiteSpace(simpleValue)) {
						template = template.Replace($"{{{key}}}", simpleValue);
						continue;
					}

					// Composite keys
					int partialIndex = 1;
					if (_dataSheet.HeadingColumn.Contains($"{key}:{partialIndex}")) {
						StringBuilder compositeValueBuilder = new();
						while (_dataSheet.TryGet(languageName, $"{key}:{partialIndex++}", out string partialValue))
							compositeValueBuilder.AppendLine(partialValue);

						string compositeValue = compositeValueBuilder.ToString();
						if (!string.IsNullOrWhiteSpace(compositeValue)) {
							template = template.Replace($"{{{key}}}", compositeValue);
							continue;
						}
					}

					Log.Error($"Key {key} not found or empty in {languageName} language!");
				}
				return template;
			}


			public static async Task Reload()
			{
				_dataSheet.Clear();
				await LoadLocalData();
				OnLanguageChange?.Invoke();
			}

		#endregion


		#region Privates

			private static IEnumerable<string> GetKeys(string rawText) =>
				Regex.Matches(rawText, @"\{(\w+)\}").Select(match => match.Groups[1].Value);

			private static SystemLanguage FirstPreferredLanguage(SystemLanguage fallback)
			{
				SystemLanguage[] preferredLanguages = _settings.PreferredLanguages.ToArray();
				SystemLanguage[] availableLanguages = Localizer.AvailableLanguages.ToArray();
				return preferredLanguages.FirstMatchOrFallback(availableLanguages, fallback);
			}


			private static async Task LoadLocalData()
			{
				foreach (LocalizationDataSource source in _settings.LocalizationDataSources) {
					try {
						switch (source.Type) {
							case LocalizationDataType.TextAsset:
								_dataSheet.JoinTSV(source.Content);
								break;

							case LocalizationDataType.StreamingAsset:
								_dataSheet.JoinTSV(await File.ReadAllTextAsync(source.Path));
								break;

							default:
								Log.Error($"Type {source.Type} undefined");
								break;
						}
					}
					catch (Exception exception) {	// A broken source never stops the others
						Log.Exception(exception, $"The localization data source {source.Type} at {source.Path} couldn't be loaded, skipped");
					}
				}

				ApplyBlacklistFilters();	// Once everything is merged and sanitized
			}

		#if (UNITY_EDITOR && ENABLE_UNITYWEBREQUEST)
			internal static async Task UpdateOnlineData()
			{
				LocalizationDataSource[] onlineSources = _settings.LocalizationDataSources
					.Where(source => (!string.IsNullOrEmpty(source.Url) && !string.IsNullOrEmpty(source.Path)))
					.ToArray();
				if (onlineSources.IsEmpty()) return;

				CancellationToken exitToken = (Application.isPlaying ? Application.exitCancellationToken : CancellationToken.None);	// Also stops when leaving Play Mode
				using CancellationTokenSource cancellationSource = CancellationTokenSource.CreateLinkedTokenSource(exitToken);
				cancellationSource.CancelAfter(TimeSpan.FromSeconds(_settings.DownloadTimeout));

				CancellationToken cancellationToken = cancellationSource.Token;
				await Task.WhenAll(onlineSources.Select(source => Fileman.FetchToFile(source.Url, source.Path, cancellationToken)));	// Failed ones are logged and left untouched
				if (exitToken.IsCancellationRequested) return;

				UnityEditor.AssetDatabase.Refresh();
				await Reload();
				Log.Info($"Localization data updated from the online sources");
			}
		#endif


			private static void ApplyBlacklistFilters()
			{
				foreach ((string key, string pattern) in _settings.BlacklistFilters) {
					int rowIndex = _dataSheet.GetHeadingRowIndex(key);
					if (rowIndex == -1) continue;	// That key isn't in the data

					Regex regex = null;
					try {
						regex = new Regex(pattern);
					}
					catch (ArgumentException exception) {
						Log.Exception(exception, $"The blacklist filter of {key} has an invalid regex \"{pattern}\"");
						continue;
					}

					List<string> filteredRow = _dataSheet.Data[rowIndex];
					for (int columnIndex = (filteredRow.Count - 1); columnIndex > 0; columnIndex--) {	// Backwards to avoid out of bounds
						if (!regex.IsMatch(filteredRow[columnIndex] ?? string.Empty)) continue;

						Log.Info($"Column {_dataSheet.HeadingRow[columnIndex]} removed by the blacklist filter of {key}");
						foreach (List<string> row in _dataSheet.Data)
							row.RemoveAt(columnIndex);
					}
				}
			}

		#endregion


		#region Properties

			public static SystemLanguage CurrentLanguage => _currentLanguage;
			public static string CurrentLanguageHeadingName => _settings.GetLanguageHeadingName(_currentLanguage);
			public static HeaderedSheet<string> DataSheet => _dataSheet;

			public static bool IsDefaultLanguage => (_currentLanguage == _settings.PreferredLanguages.First());
			public static IEnumerable<string> AvailableLanguageNames => Localizer.AvailableLanguages.Select(language => language.ToLanguageName());
			public static IEnumerable<SystemLanguage> AvailableLanguages => _dataSheet.HeadingRow
				.Select(heading => (success: _settings.TryGetLanguage(heading, out SystemLanguage language), language))
				.Where(parsing => parsing.success)
				.Select(parsing => parsing.language);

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