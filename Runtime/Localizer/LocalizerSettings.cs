#if ENABLE_LOCALIZER


using DragonResonance.Behaviours;
using Praenaris.Extensions;
using Praenaris.Serializables;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;


namespace DragonResonance.Localizer
{
	[CreateAssetMenu(menuName = "Praenaris/Settings/Localizer", fileName = "New Localizer Settings")]
	public class LocalizerSettings : SingletonScriptableObject<LocalizerSettings>
	{
		[Range(1, 60)] public int DownloadTimeout = 15;
		public SerializableKeyValuePair<string, string>[] BlacklistFilters = { };
		public SystemLanguage[] LanguageFallbacks = {
			SystemLanguage.English,
			SystemLanguage.French,
			SystemLanguage.Italian,
			SystemLanguage.German,
			SystemLanguage.Spanish,
			SystemLanguage.Japanese,
			SystemLanguage.ChineseSimplified,
		};
		public LocalizationDataSource[] LocalizationDataSources = { };

		public string KeysHeading = "Key";
		public SerializableKeyValuePair<SystemLanguage, string>[] LanguageHeadings = {
			new() { Key = SystemLanguage.English, Value = "English" },
			new() { Key = SystemLanguage.French, Value = "French" },
			new() { Key = SystemLanguage.Italian, Value = "Italian" },
			new() { Key = SystemLanguage.German, Value = "German" },
			new() { Key = SystemLanguage.Spanish, Value = "Spanish" },
			new() { Key = SystemLanguage.Japanese, Value = "Japanese" },
			new() { Key = SystemLanguage.ChineseSimplified, Value = "ChineseSimplified" },
		};


		#region Publics

			public string GetLanguageHeadingName(SystemLanguage language) => this.LanguageHeadings.GetValueOrDefault(language, language.ToLanguageName());

			public bool TryGetLanguage(string languageName, out SystemLanguage language)
			{
				if (this.LanguageHeadings.TryGetKey(languageName, out language)) return true;

				SystemLanguage manuallyParsedLanguage = languageName.ToSystemLanguageAsLanguageName();
				language = (!this.LanguageHeadings.ContainsKey(manuallyParsedLanguage) ? manuallyParsedLanguage : SystemLanguage.Unknown);	// To ask for a listed language, the right value should have been used
				return (language != SystemLanguage.Unknown);
			}

		#endregion


		#region Properties

			public SystemLanguage SystemLanguage => Application.systemLanguage;
			public IEnumerable<SystemLanguage> PreferredLanguages => new[] { this.SystemLanguage }.Concat(this.LanguageFallbacks);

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