namespace Remains.Domain
{
    // TravelReply keeps its Russian reason for network compatibility. Only the recipient resolves UI text.
    public static class TravelNotice
    {
        public const string Combat="Нельзя использовать во время боя!";
        public const string Done="Переход завершён.";
        public const string Blocked="Вход перекрыт. Освободите проход с другой стороны.";
        public const string Unsupported="На другой стороне нет опоры. Выберите другой путь.";
        public const string Unavailable="Этот маршрут недоступен.";
        public const string Closer="Подойдите к точке перехода ближе.";
        public const string Paused="Уровень остановлен. Дождитесь возобновления перед входом.";
        public const string Down="Персонаж без сознания и не может перейти самостоятельно.";
        public const string Disconnected="Персонаж не подключён к сессии.";
        public const string Changed="Состояние персонажа изменилось. Повторите переход.";
        public const string Destination="Назначение точки перехода изменилось.";
        public const string Timeout="Подтверждение перехода не получено. Проверьте подключение и повторите попытку.";
        public const string UseMap="Выберите место на карте в хабе.";
        public const string Exit="Вернуться в хаб можно через выходную дверь.";
        public const string Creation="Не удалось создать завод. Подробности — в журнале.";
        static string Key(string reason)=>reason switch
            {
                Combat=>"info:noUseCombat[0]/n[0]",
                Done=>"travel.done",
                Blocked=>"travel.blocked",
                Unsupported=>"travel.unsupported",
                Unavailable=>"travel.unavailable",
                Closer=>"travel.closer",
                Paused=>"travel.paused",
                Down=>"travel.down",
                Disconnected=>"travel.disconnected",
                Changed=>"travel.changed",
                Destination=>"travel.destination",
                Timeout=>"travel.timeout",
                UseMap=>"travel.usemap",
                Exit=>"travel.exit",
                Creation=>"travel.creation",
                _=>null
            };

        public static string ForReply(string reason)=>reason==null || Key(reason)!=null ? reason : Unavailable;

        public static string Localize(string reason)
        {
            if(reason==null)return null;
            string key=Key(reason);
            if(key==null)
            {
                UnityEngine.Debug.LogWarning($"Неизвестный ответ перехода «{reason}». Показано сообщение о недоступном маршруте.");
                return Localize(Unavailable);
            }
            if(reason==Combat)return Remains.Content.GameLocalization.Text(key,reason,nameof(TravelNotice));
            return Remains.Content.GameLocalization.UiText(key,reason,nameof(TravelNotice));
        }
    }
}
