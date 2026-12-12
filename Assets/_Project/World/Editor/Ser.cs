using System;
using System.Collections;
using UnityEditor;
using Object = UnityEngine.Object;

namespace Voxelheim.World.EditorTools
{
    /// <summary>Sets private [SerializeField]s through SerializedObject (scene/asset builders only).</summary>
    internal static class Ser
    {
        public static void Set(Object target, params (string path, object value)[] values)
        {
            var so = new SerializedObject(target);
            foreach (var (path, value) in values)
            {
                var p = so.FindProperty(path) ?? throw new InvalidOperationException($"{target.GetType().Name}.{path} not found");
                Assign(p, value);
            }

            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void Assign(SerializedProperty p, object value)
        {
            switch (value)
            {
                case null: p.objectReferenceValue = null; break;
                case string s: p.stringValue = s; break;
                case bool b: p.boolValue = b; break;
                case int i: p.intValue = i; break;
                case float f: p.floatValue = f; break;
                case UnityEngine.Vector3 v: p.vector3Value = v; break;
                case Object o: p.objectReferenceValue = o; break;
                case Action<SerializedProperty> custom: custom(p); break;
                case IList list:
                    p.arraySize = list.Count;
                    for (var k = 0; k < list.Count; k++) Assign(p.GetArrayElementAtIndex(k), list[k]);
                    break;
                default: throw new NotSupportedException(value.GetType().Name);
            }
        }
    }
}
