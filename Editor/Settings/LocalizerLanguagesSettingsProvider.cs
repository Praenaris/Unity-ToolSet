#if UNITY_EDITOR && ENABLE_LOCALIZER


using DragonResonance.Localizer;
using UnityEditor;
using UnityEngine;


namespace DragonResonance.Editor.Settings
{
	public class LocalizerLanguagesSettingsProvider : AScriptableSettingsProvider<LocalizerSettings>
	{
		private const string SettingsPath = "Project/Praenaris/Localizer/Languages";


		#region Constructors

			[SettingsProvider]
			public static SettingsProvider Create() => new LocalizerLanguagesSettingsProvider(SettingsPath, SettingsScope.Project);

			public LocalizerLanguagesSettingsProvider(string path, SettingsScope scope) : base(path, scope) { }

		#endregion


		#region Publics

			internal static bool IsLanguagesProperty(string propertyName) => (propertyName is
				nameof(LocalizerSettings.KeysHeading) or
				nameof(LocalizerSettings.LanguageHeadings));

		#endregion


		#region Inheritables

			protected override void OnBeforeGUI(string searchContext) =>
				EditorGUILayout.HelpBox($"The headings of the data sheet columns, both keys and each language's. A language not listed is returned by its name ({nameof(SystemLanguage.English)}, {nameof(SystemLanguage.ChineseSimplified)}...).", MessageType.None);

			protected override bool OnPropertyGUI(SerializedProperty property) => !IsLanguagesProperty(property.name);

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