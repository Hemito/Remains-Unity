namespace Remains.Domain
{
    // Keep the existing reply payload. Resolve built-in notices only on the receiving client.
    public static class DepositNotice
    {
        public const string Aim="Сначала возьмите предмет и укажите курсором направление броска.";
        public const string Shape="Бросок недоступен: у предмета не подготовлена физическая форма. Подробности — в журнале.";
        public const string Reserved="Это количество уже зарезервировано или недоступно.";
        public const string ThrowPending="Бросаем предмет… Количество зарезервировано.";
        public const string DepositPending="Внесение ожидает сохранения копий мира. Количество зарезервировано.";
        public const string Thrown="Предмет брошен.";
        public const string Stored="Внесение в контейнер сохранено.";
        public const string Changed="Состояние персонажа изменилось. Внесение отменено.";
        public const string Completed="Операция уже завершена; проверьте содержимое контейнера.";
        public const string Throwing="Бросаем предмет…";
        public const string Confirming="Внесение подтверждается копиями мира…";
        public const string Loose="Брошенный предмет можно подобрать. Для внесения нужен контейнер.";
        public const string Duplicate="Операция внесения уже обработана или не имеет ID.";
        public const string Missing="Отправитель или контейнер больше недоступен.";
        public const string Quantity="Указанное количество недоступно. Обновите выбор.";
        public const string Debited="Расход предмета уже зарегистрирован или состояние изменилось.";
        public const string Paused="Область на паузе. Передача предметов временно недоступна.";
        public const string Origin="Бросок предмета недоступен: состояние или точка запуска изменились.";
        public const string Body="Инвентарь этого персонажа недоступен.";
        public const string Incapacitated="Подбор недоступен: персонаж не может действовать.";
        public const string Level="Контейнер находится в другой локации.";
        public const string Closer="Подойдите ближе к контейнеру.";

        public static string Localize(string reason)
        {
            string key=reason switch
            {
                Aim=>"deposit.aim",
                Shape=>"deposit.shape",
                Reserved=>"deposit.reserved",
                ThrowPending=>"deposit.throwpending",
                DepositPending=>"deposit.depositpending",
                Thrown=>"deposit.thrown",
                Stored=>"deposit.stored",
                Changed=>"deposit.changed",
                Completed=>"deposit.completed",
                Throwing=>"deposit.throwing",
                Confirming=>"deposit.confirming",
                Loose=>"deposit.loose",
                Duplicate=>"deposit.duplicate",
                Missing=>"deposit.missing",
                Quantity=>"deposit.quantity",
                Debited=>"deposit.debited",
                Paused=>"deposit.paused",
                Origin=>"deposit.origin",
                Body=>"deposit.body",
                Incapacitated=>"deposit.incapacitated",
                Level=>"deposit.level",
                Closer=>"deposit.closer",
                _=>null
            };
            // Custom rules own their messages.
            return key==null?reason:Remains.Content.GameLocalization.UiText(key,reason,nameof(DepositNotice));
        }
    }
}
