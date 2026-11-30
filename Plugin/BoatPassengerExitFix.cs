using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

namespace MscCoop.Plugin
{
    /// <summary>
    /// Repairs WreckMP's generated boat passenger FSMs after NetBoatManager creates them.
    /// WreckMP clones the Ky laj ani PlayerFunctions prefab for both BOAT seats but,
    /// unlike NetVehicle.AddPassengerSeat, does not rebind the speed check and passenger label.
    /// </summary>
    internal static class BoatPassengerExitFix
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static float _nextScan;
        private static int _lastBoatId;
        private static int _lastFixedCount;

        public static void Update()
        {
            if (Time.realtimeSinceStartup < _nextScan) return;
            _nextScan = Time.realtimeSinceStartup + 0.5f;

            try
            {
                GameObject boat = GameObject.Find("BOAT");
                if (boat == null) return;
                Rigidbody boatBody = boat.GetComponent<Rigidbody>();
                if (boatBody == null) return;

                int boatId = boat.GetInstanceID();
                if (_lastBoatId != boatId)
                {
                    _lastBoatId = boatId;
                    _lastFixedCount = 0;
                }

                Transform[] children = boat.GetComponentsInChildren<Transform>(true);
                int repaired = 0;
                int triggers = 0;
                for (int i = 0; i < children.Length; i++)
                {
                    Transform root = children[i];
                    if (root == null || !root.name.StartsWith("MPPlayerFunctions_", StringComparison.Ordinal))
                        continue;

                    Component[] components = root.GetComponentsInChildren<Component>(true);
                    for (int j = 0; j < components.Length; j++)
                    {
                        Component component = components[j];
                        if (component == null || component.GetType().Name != "PlayMakerFSM" ||
                            !String.Equals(component.gameObject.name, "PassengerTrigger", StringComparison.Ordinal))
                            continue;

                        triggers++;
                        if (RepairPassengerFsm(component, boatBody))
                            repaired++;
                    }
                }

                if (repaired > 0 && repaired != _lastFixedCount)
                {
                    _lastFixedCount = repaired;
                    Debug.Log("[MSC Coop] Boat passenger exit repair applied. Trigger(s): " +
                        triggers + "; corrected: " + repaired + "; speed target: BOAT; passenger label: Passenger_BOAT.");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[MSC Coop] Boat passenger exit repair skipped: " + ex.Message);
            }
        }

        private static bool RepairPassengerFsm(Component fsmComponent, Rigidbody boatBody)
        {
            object fsm = ReadMember(fsmComponent, "Fsm");
            if (fsm == null) return false;

            object statesObject = ReadMember(fsmComponent, "FsmStates");
            if (statesObject == null) statesObject = ReadMember(fsm, "States");
            IEnumerable states = statesObject as IEnumerable;
            if (states == null) return false;

            bool velocityFixed = false;
            bool passengerLabelFixed = false;

            foreach (object state in states)
            {
                if (state == null) continue;
                string stateName = Convert.ToString(ReadMember(state, "Name"));
                object actionsObject = ReadMember(state, "Actions");
                IEnumerable actions = actionsObject as IEnumerable;
                if (actions == null) continue;

                foreach (object action in actions)
                {
                    if (action == null) continue;
                    string actionName = action.GetType().Name;

                    if (String.Equals(stateName, "Check speed", StringComparison.Ordinal) &&
                        String.Equals(actionName, "GetVelocity", StringComparison.Ordinal))
                    {
                        object ownerDefault = ReadMember(action, "gameObject");
                        object fsmGameObject = ownerDefault == null ? null : ReadMember(ownerDefault, "GameObject");
                        if (ownerDefault == null)
                        {
                            Type ownerType = GetMemberType(action, "gameObject");
                            if (ownerType != null)
                            {
                                try { ownerDefault = Activator.CreateInstance(ownerType); }
                                catch { ownerDefault = null; }
                            }
                        }
                        if (ownerDefault != null && fsmGameObject == null)
                        {
                            Type gameObjectType = GetMemberType(ownerDefault, "GameObject");
                            if (gameObjectType != null)
                            {
                                try { fsmGameObject = Activator.CreateInstance(gameObjectType); }
                                catch { fsmGameObject = null; }
                            }
                        }

                        if (ownerDefault != null && fsmGameObject != null)
                        {
                            bool valueSet = WriteMember(fsmGameObject, "Value", boatBody.gameObject);
                            bool optionSet = WriteMember(ownerDefault, "OwnerOption", 1);
                            bool referenceSet = WriteMember(ownerDefault, "GameObject", fsmGameObject);
                            WriteMember(action, "gameObject", ownerDefault);
                            object verifyFsmObject = ReadMember(ownerDefault, "GameObject");
                            object verify = ReadMember(verifyFsmObject, "Value");
                            velocityFixed = valueSet && optionSet && referenceSet &&
                                verify != null && System.Object.ReferenceEquals(verify, boatBody.gameObject);
                        }
                    }

                    if (String.Equals(stateName, "Player in car", StringComparison.Ordinal) &&
                        String.Equals(actionName, "SetStringValue", StringComparison.Ordinal))
                    {
                        object fsmString = ReadMember(action, "stringValue");
                        if (fsmString == null)
                        {
                            Type memberType = GetMemberType(action, "stringValue");
                            if (memberType != null)
                            {
                                try { fsmString = Activator.CreateInstance(memberType); }
                                catch { fsmString = null; }
                            }
                        }

                        if (fsmString != null && WriteMember(fsmString, "Value", "Passenger_" + boatBody.transform.name))
                        {
                            WriteMember(action, "stringValue", fsmString);
                            object verify = ReadMember(fsmString, "Value");
                            passengerLabelFixed = String.Equals(Convert.ToString(verify),
                                "Passenger_" + boatBody.transform.name, StringComparison.Ordinal);
                        }
                    }
                }
            }

            return velocityFixed && passengerLabelFixed;
        }

        private static object ReadMember(object target, string name)
        {
            if (target == null) return null;
            Type type = target.GetType();
            FieldInfo field = type.GetField(name, Flags);
            if (field != null) return field.GetValue(target);
            PropertyInfo property = type.GetProperty(name, Flags);
            if (property != null && property.CanRead) return property.GetValue(target, null);
            return null;
        }

        private static Type GetMemberType(object target, string name)
        {
            if (target == null) return null;
            Type type = target.GetType();
            FieldInfo field = type.GetField(name, Flags);
            if (field != null) return field.FieldType;
            PropertyInfo property = type.GetProperty(name, Flags);
            return property == null ? null : property.PropertyType;
        }

        private static bool WriteMember(object target, string name, object value)
        {
            if (target == null) return false;
            try
            {
                Type type = target.GetType();
                FieldInfo field = type.GetField(name, Flags);
                if (field != null)
                {
                    field.SetValue(target, Coerce(value, field.FieldType));
                    return true;
                }

                PropertyInfo property = type.GetProperty(name, Flags);
                if (property != null && property.CanWrite)
                {
                    property.SetValue(target, Coerce(value, property.PropertyType), null);
                    return true;
                }
            }
            catch { }
            return false;
        }

        private static object Coerce(object value, Type targetType)
        {
            if (value == null || targetType == null) return value;
            if (targetType.IsInstanceOfType(value)) return value;
            if (targetType.IsEnum) return Enum.ToObject(targetType, Convert.ToInt32(value));
            return Convert.ChangeType(value, targetType);
        }
    }
}
