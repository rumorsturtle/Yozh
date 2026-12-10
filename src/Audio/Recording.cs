namespace Yozh.Audio
{
    /// <summary>
    /// Одна запись голоса: звук, язык (на момент нажатия) и распознанный текст.
    /// Последняя удачная запись хранится, пока не появится новая, - её можно вставить повторно.
    /// </summary>
    internal sealed class Recording
    {
        public readonly byte[] Pcm;
        public readonly string Language;

        /// <summary>Текст; пока запись не распознана (или распознавание не удалось) - пусто.</summary>
        public string Text;

        public Recording(byte[] pcm, string language)
        {
            Pcm = pcm;
            Language = language;
        }
    }
}
