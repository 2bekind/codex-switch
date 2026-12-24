// The contents of this file are subject to the Common Public Attribution License Version 1.0 (the “License”); you may not use this file except in compliance with the License. You may obtain a copy of the License at https://opensource.org/license/cpal-1.0. The License is based on the Mozilla Public License Version 1.1 but Sections 14 and 15 have been added to cover use of software over a computer network and provide for limited attribution for the Original Developer. In addition, Exhibit A has been modified to be consistent with Exhibit B.
// Software distributed under the License is distributed on an “AS IS” basis, WITHOUT WARRANTY OF ANY KIND, either express or implied. See the License for the specific language governing rights and limitations under the License.
// The Original Code is Codex Switch.
// 
// The Initial Developer of the Original Code is swix. All portions of the code written by swix are Copyright (c) 2026. All Rights Reserved.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace CodexSwitch
{
    public static class Language
    {
        static string code = Detect(CultureInfo.CurrentUICulture);
        static readonly Dictionary<string, string> english = Translations();
        public static event EventHandler Changed;
        public static bool English { get { return code == "en"; } }
        public static string Code { get { return code.ToUpperInvariant(); } }
        public static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(English ? "en-US" : "ru-RU"); } }
        public static string Detect(CultureInfo culture) { return culture.TwoLetterISOLanguageName == "ru" ? "ru" : "en"; }
        static string SettingsPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CodexSwitch", "language.txt"); } }
        public static void Initialize()
        {
            code = Detect(CultureInfo.CurrentUICulture);
            try { var saved = LocalFiles.ReadText(SettingsPath).Trim(); if (saved == "ru" || saved == "en") code = saved; }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        public static void Set(string value, bool save)
        {
            if (value != "ru" && value != "en") throw new ArgumentException("Unknown language");
            if (save) LocalFiles.SaveSetting(SettingsPath, value);
            if (value == code) return;
            code = value;
            var changed = Changed; if (changed != null) changed(null, EventArgs.Empty);
        }
        public static string Text(string value)
        {
            if (value == null || !English) return value;
            string translated;
            if (english.TryGetValue(value, out translated)) return translated;
            const string switchPrefix = "Переключиться на «";
            if (value.StartsWith(switchPrefix, StringComparison.Ordinal) && value.EndsWith("»?", StringComparison.Ordinal)) return "Switch to “" + value.Substring(switchPrefix.Length, value.Length - switchPrefix.Length - 2) + "”?";
            if (value.StartsWith("Иконки: coolicons", StringComparison.Ordinal)) return "Icons: coolicons — Kryston Schwarze\ngithub.com/krystonschwarze/coolicons\nCC BY 4.0 · creativecommons.org/licenses/by/4.0/\nAdapted to WPF: colors and sizes";
            return value;
        }
        public static string Source(string value)
        {
            if (value == null) return "";
            foreach (var pair in english) if (pair.Value.Length > 0 && pair.Value == value) return pair.Key;
            const string prefix = "Switch to “";
            if (value.StartsWith(prefix, StringComparison.Ordinal) && value.EndsWith("”?", StringComparison.Ordinal)) return "Переключиться на «" + value.Substring(prefix.Length, value.Length - prefix.Length - 2) + "»?";
            return value;
        }
        public static string Accounts(int count)
        {
            if (English) return count + (count == 1 ? " account" : " accounts");
            return count + " " + (count % 100 >= 11 && count % 100 <= 14 ? "аккаунтов" : count % 10 == 1 ? "аккаунт" : count % 10 >= 2 && count % 10 <= 4 ? "аккаунта" : "аккаунтов");
        }
        static Dictionary<string, string> Translations()
        {
            return new Dictionary<string, string> {
                { "Понятно", "OK" },
                { "Сбросы: ", "Resets: " },
                { "Доступные сбросы лимитов Codex", "Available Codex limit resets" },
                { "Дата недоступна", "Date unavailable" },
                { "Добавление аккаунта", "Adding an account" },
                { "Не удалось добавить аккаунт. Попробуй ещё раз.", "Could not add the account. Please try again." },
                { "Этот аккаунт уже есть в списке. Его данные обновлены.", "This account is already in the list. Its sign-in has been updated." },
                { "Не удалось переключить аккаунт", "Could not switch accounts" },
                { "Не удалось переключить аккаунт. Входы сохранены. Попробуй ещё раз.", "Could not switch accounts. Your saved sign-ins are intact. Try again." },
                { "Не удалось проверить вход. Текущий Codex не закрыт. Проверь подключение и повтори попытку.", "Could not check this sign-in. Your current Codex session remains open. Check your connection and try again." },
                { "Проверка вернула другой аккаунт. Переключение отменено, текущий Codex не закрыт.", "The sign-in check returned a different account. Switching was cancelled and your current Codex session remains open." },
                { "Не удалось проверить вход. Текущий Codex не закрыт. Попробуй ещё раз.", "Could not check this sign-in. Your current Codex session remains open. Try again." },
                { "Этот вход больше не действует. Нажми «Добавить» и войди заново именно в нужный аккаунт. Текущий Codex не закрыт.", "This sign-in is no longer valid. Click Add and sign in to the account you want to use. Your current Codex session remains open." },
                { "Включить тёмную тему", "Switch to dark theme" },
                { "Включить светлую тему", "Switch to light theme" },
                { "Светлая тема", "Light theme" },
                { "Тёмная тема", "Dark theme" },
                { "Аккаунты", "Accounts" },
                { "Сохранённые входы", "Saved accounts" },
                { "Добавить", "Add" },
                { "Свернуть", "Minimize" },
                { "Закрыть", "Close" },
                { "Открыть", "Open" },
                { "Выйти", "Quit" },
                { "Настройки", "Settings" },
                { "Система", "System" },
                { "Оформление", "Appearance" },
                { "Прочее", "Other" },
                { "Поддержать :>", "Support :>" },
                { "Анонсы сбросов от Tibo", "Reset announcements from Tibo" },
                { "Сброс лимитов Codex", "Codex limit reset" },
                { "Сегодня", "Today" },
                { "Завтра", "Tomorrow" },
                { "до", "by" },
                { "в", "at" },
                { "около", "around" },
                { "Скрыть до завтра", "Hide until tomorrow" },
                { "Открыть пост Tibo в X", "Open Tibo’s post on X" },
                { "Автосмена", "Auto-switch" },
                { "Включить", "Enable" },
                { "Автоматически переключаться на другой аккаунт, когда заканчиваются лимиты.", "Automatically switch to another account when you reach a usage limit." },
                { "Автоматический перезапуск Codex может прервать выполняемые задачи.", "Restarting Codex automatically may interrupt running tasks." },
                { "Аккаунт автоматически изменён", "Account switched automatically" },
                { "Лимит на аккаунте {0} закончился. Выполнен вход в {1}.", "{0} reached a usage limit. Signed in to {1}." },
                { "Выполнен вход в {0}.", "Signed in to {0}." },
                { "Нет доступных аккаунтов", "No accounts available" },
                { "Автосмена продолжит работу после восстановления лимитов.", "Auto-switch will resume when limits reset." },
                { "Автозагрузка", "Launch at startup" },
                { "Открывать скрытым", "Start hidden" },
                { "При автозагрузке приложение останется в трее", "Keep the app in the tray when Windows starts" },
                { "Уведомления", "Notifications" },
                { "Восстановление лимита на 5 часов", "Five-hour limit restored" },
                { "Восстановление недельного лимита", "Weekly limit restored" },
                { "Окончание подписки", "Subscription expired" },

                { "Добавить аккаунт", "Add account" },
                { "Показать списком", "Show as list" },
                { "Показать сеткой", "Show as grid" },
                { "Показать карточками", "Show as cards" },
                { "Обновить аккаунты", "Refresh accounts" },
                { "Добавь аккаунт через ChatGPT.\nТекущий вход Codex сохранится автоматически.", "Add an account through ChatGPT.\nYour current Codex account will be saved automatically." },
                { "Открыть аватарку", "View avatar" },
                { "Изменить заметку аккаунта", "Edit account note" },
                { "Имя и заметка", "Name and note" },
                { "Изменить имя и заметку аккаунта", "Edit account name and note" },
                { "Убрать аккаунт", "Remove account" },
                { "Убрать аккаунт из списка", "Remove account from list" },
                { "Подключение к Codex…", "Connecting to Codex…" },
                { "Вернуть предыдущий", "Restore previous" },
                { "Данные", "Data" },
                { "Открыть папку данных", "Open data folder" },
                { "Имя", "Name" },
                { "Название аккаунта", "Account name" },
                { "Заметка", "Note" },
                { "Заметка к аккаунту", "Account note" },
                { "Открыть вход ChatGPT", "Open ChatGPT sign-in" },
                { "Отмена", "Cancel" },
                { "Продолжить", "Continue" },
                { "Сменить язык", "Switch language" },
                { "Аккаунт", "Account" },
                { "Сохранить", "Save" },
                { "Убрать из списка?", "Remove from list?" },
                { "Текущий вход Codex не изменится. Чтобы вернуть аккаунт в список, понадобится войти снова.", "Your current Codex sign-in will stay active. To add this account again, you will need to sign in." },
                { "Убрать", "Remove" },
                { "Нет данных", "No data" },
                { "Нет связи", "Offline" },
                { "Войди снова", "Sign in again" },
                { "Список обновлён.", "Accounts refreshed." },
                { "В Codex нет активного входа.", "No account is signed in to Codex." },
                { "Введи название аккаунта.", "Enter an account name." },
                { "Аккаунт убран из списка.", "Account removed." },
                { "Перезапустить", "Restart" },
                { "Codex перезапустится. Дождись завершения задач перед переключением.", "Codex will restart. Wait for running tasks to finish before switching." },
                { "Вернуть предыдущий вход?", "Restore previous sign-in?" },
                { "Codex перезапустится с аккаунтом из последней резервной копии.", "Codex will restart with the account from the last backup." },
                { "Переключение…", "Switching…" },
                { "Codex закроется и откроется с выбранным аккаунтом.", "Codex will restart with the selected account." },
                { "Войди в нужный аккаунт на странице ChatGPT. Текущий вход Codex останется активным.", "Sign in to the account you want on the ChatGPT page. Your current Codex account will stay active." },
                { "Время ожидания входа истекло. Нажми «Добавить аккаунт» и попробуй ещё раз.", "Sign-in timed out. Click Add account and try again." },
                { "Вход не завершён. Повтори попытку через официальный вход ChatGPT.", "Sign-in did not finish. Try again through the official ChatGPT sign-in." },
                { "Вход обновлён.", "Sign-in updated." },
                { "Аккаунт добавлен.", "Account added." },
                { "Добавление отменено.", "Adding account canceled." },
                { "Вход завершён, но Windows не удалила временную папку авторизации. Она находится в папке данных приложения.", "Sign-in finished, but Windows could not remove the temporary sign-in folder. You can find it in the app data folder." },
                { "Дождись завершения переключения.", "Wait for the account switch to finish." },
                { "Не удалось выполнить действие. Входы сохранены. Закройте приложение и попробуйте снова.", "The action failed. Your saved sign-ins are safe. Close the app and try again." },
                { "Не удалось выполнить действие. Входы сохранены; попробуй ещё раз.", "The action failed. Your saved sign-ins are safe. Try again." },
                { "Windows запретила доступ к файлам. Проверь права доступа к папке данных и папке Codex.", "Windows denied file access. Check permissions for the app data folder and Codex folder." },
                { "Не удалось прочитать или сохранить файл. Освободи место на диске и повтори действие.", "Could not read or save the file. Free up disk space and try again." },
                { "Ошибка Windows (код ", "Windows error (code " },
                { "). Подробности сохранены в switch.log в папке данных.", "). Details are saved in switch.log in the data folder." },
                { "CODEX_HOME должен содержать полный путь к папке Codex.", "CODEX_HOME must contain the full path to the Codex folder." },
                { "Codex настроен на другое хранилище входов. Эта версия переключает только локальный auth.json; настройка Codex не изменена.", "Codex uses a different credential store. This version can only switch local auth.json files. Your Codex settings have not been changed." },
                { "Подписка", "Subscription" },
                { "До ", "Until " },
                { "Добавить заметку", "Add a note" },
                { "Неделя", "Week" },
                { " дн.", " d" },
                { " ч", " h" },
                { " мин", " min" },
                { "Лимит Codex", "Codex limit" },
                { "Лимиты Codex", "Codex limits" },
                { "Сброс не указан", "Reset time unavailable" },
                { "Ожидаем сброс", "Waiting for reset" },
                { "Сброс через ", "Resets in " },
                { " д ", " d " },
                { " ч ", " h " },
                { " м", " min" },
                { "Обновлено ", "Updated " },
                { "\nСброс ", "\nResets " },
                { "Данные устарели", "Out of date" },
                { "% осталось", "% left" },
                { "Загрузка…", "Loading…" },
                { "\nШкала: 31 день. Конец текущего оплаченного периода.", "\nScale: 31 days. End of the current paid period." },
                { "Обновить лимиты: кнопка ↻ или Ctrl+R", "Refresh limits: refresh button or Ctrl+R" },
                { "Данные подписки от ", "Subscription data from " },
                { "Текущий оплаченный период", "Current paid period" },
                { "Оплаченный период до ", "Paid through " },
                { "Ещё ", "" },
                { " · до ", " · until " },
                { "Сейчас", "Current" },
                { "Открыть Codex", "Open Codex" },
                { "Переключить", "Switch" },
                { "Проверяем выбранный аккаунт…", "Checking the selected account…" },
                { "Связь с Codex потеряна. Повтори переключение.", "Connection to Codex lost. Try switching again." },
                { "Окно и текущий чат останутся открыты. Дождись завершения задач.", "Your window and chat will stay open. Wait for running tasks to finish." },
                { "Переключение отменено. Предыдущий вход восстановлен.", "Switch cancelled. Previous sign-in restored." },
                { "Не удалось подтвердить вход. Перезапусти Codex перед продолжением.", "Could not verify sign-in. Restart Codex before continuing." },
                { "Аккаунт ", "Account " },
                { "5 часовой", "5-hour" },
                { "недельный", "weekly" },
                { "Ваш ", "Your " },
                { " лимит на аккаунте ", " limit for account " },
                { " был восстановлен", " has been restored" },
                { "Ваша подписка ", "Your " },
                { " на аккаунте ", " subscription for account " },
                { " истекла", " has expired" },
                { "Скрыть почту", "Hide email" },
                { "Показать почту", "Show email" },
                { "Не удалось прочитать вход ChatGPT. Войдите в Codex через ChatGPT и попробуйте снова.", "Could not read the ChatGPT sign-in. Sign in to Codex through ChatGPT and try again." },
                { "Повреждён список аккаунтов. Зашифрованные входы сохранены в папке данных.", "The account list is damaged. Encrypted sign-ins are saved in the data folder." },
                { "Неверный формат списка аккаунтов. Данные не изменены.", "Invalid account list format. No data has been changed." },
                { "Неверный идентификатор аккаунта.", "Invalid account ID." },
                { "Windows не смогла расшифровать вход. Откройте приложение под тем же пользователем Windows или добавьте аккаунт заново.", "Windows could not decrypt the sign-in. Open the app as the same Windows user or add the account again." },
                { "Сохранённый вход принадлежит другому аккаунту.", "The saved sign-in belongs to a different account." },
                { "Codex ещё открыт. Закройте его и повторите переключение.", "Codex is still open. Close it and try switching again." },
                { "Текущий вход не удалось сохранить. Переключение отменено.", "Could not save the current sign-in. Switching was canceled." },
                { "Codex снова открылся. Повторите переключение после его закрытия.", "Codex reopened. Close it before trying again." },
                { "После запуска Codex выбранный вход изменился. Предыдущий вход будет восстановлен.", "The selected sign-in changed after Codex started. The previous sign-in will be restored." },
                { "Codex не удалось запустить или закрыть. Предыдущий вход сохранён: используйте «Вернуть предыдущий вход» после закрытия Codex.", "Could not start or close Codex. The previous sign-in was saved. Close Codex and use Restore previous." },
                { "Windows слишком долго ищет Codex. Попробуйте обновить список.", "Finding Codex took too long. Try refreshing the list." },
                { "Не найден установленный Codex из Microsoft Store.", "The Microsoft Store version of Codex was not found." },
                { "Не найден файл запуска Codex.", "The Codex executable was not found." },
                { "Не найден модуль входа Codex.", "The Codex sign-in module was not found." },
                { "Windows не разрешила проверить процесс Codex (код ", "Windows could not inspect the Codex process (code " },
                { "). Закройте Codex вручную и повторите действие.", "). Close Codex manually and try again." },
                { "Windows не смогла закрыть Codex (код ", "Windows could not close Codex (code " },
                { "). Текущий вход не изменён. Закройте Codex вручную и повторите переключение.", "). Your current sign-in has not changed. Close Codex manually and try switching again." },
                { "Codex не завершился вовремя. Текущий вход не изменён.", "Codex did not close in time. Your current sign-in has not changed." },
                { "Windows не разрешила проверить окно Codex (код ", "Windows could not inspect the Codex window (code " },
                { "Не удалось закрыть все окна Codex.", "Could not close all Codex windows." },
                { "Windows не запустила Codex. Предыдущий вход восстановлен; откройте Codex обычным способом.", "Windows did not start Codex. The previous sign-in was restored. Open Codex normally." },
                { "Уведомления о лимитах и подписке включены.", "Limit and subscription notifications are enabled." },
                { "Личный", "Personal" },
                { "Рабочий", "Work" },
                { "Для своих проектов", "Personal projects" },
                { "Задачи и рабочие чаты", "Tasks and work chats" },
            };
        }
    }
}
