using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Инспектор карты: кнопка «Добавить эффект» и превью описания (база / улучшение).</summary>
[CustomEditor(typeof(CardDefinition))]
public class CardDefinitionEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var card = (CardDefinition)target;

        EditorGUILayout.Space();
        if (GUILayout.Button("Add effect..."))
        {
            var menu = new GenericMenu();
            foreach (var t in TypeCache.GetTypesDerivedFrom<CardEffect>().Where(t => !t.IsAbstract).OrderBy(t => t.Name))
            {
                var type = t;
                menu.AddItem(new GUIContent(type.Name.Replace("Effect", "")), false, () =>
                {
                    Undo.RecordObject(card, "Add Card Effect");
                    card.effects.Add((CardEffect)System.Activator.CreateInstance(type));
                    EditorUtility.SetDirty(card);
                });
            }
            menu.ShowAsContext();
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Text preview", EditorStyles.boldLabel);
        var normal = new CardInstance(card, false);
        EditorGUILayout.HelpBox($"{normal.Name}  [{normal.Cost}]\n{normal.BuildDescription(null, false)}", MessageType.None);
        if (card.canUpgrade)
        {
            var up = new CardInstance(card, true);
            EditorGUILayout.HelpBox($"{up.Name}  [{up.Cost}]\n{up.BuildDescription(null, false)}\n\nForge: {CardForge.DescribeUpgrade(normal)}",
                MessageType.None);
        }
    }
}
