using UnityEngine;

public class PassportHandItem : HandItemAction
{
    private void Awake()
    {
        // Подсказка по умолчанию при удержании паспорта в руке
        if (string.IsNullOrWhiteSpace(GetUsePrompt()))
        {
            // Если поле usePrompt в HandItemAction приватное/защищенное, задайте текст прямо в инспекторе префаба
        }
    }

    public override void Use(PlayerController player)
    {
        PassportInspectUI inspectUI = FindFirstObjectByType<PassportInspectUI>();
        if (inspectUI != null)
        {
            inspectUI.OpenInspection();
        }
        else
        {
            Debug.LogWarning("На сцене не найден компонент PassportInspectUI!");
        }
    }
}
