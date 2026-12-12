using System;
using System.Collections.Generic;
using DynamicMaps.Data;
using DynamicMaps.UI.Components;
using UnityEngine;

namespace DynamicMaps.ExternalModSupport
{
    internal enum ExternalMapKind
    {
        Mini,
        Main
    }

    internal sealed class ExternalMapRegistrationHandler
    {
        internal sealed class Registration
        {
            internal readonly string OwnerId;
            internal readonly MainMapController MainController = new(false);
            internal readonly MiniMapController MiniController = new();
            internal RectTransform Host;
            internal ExternalMapKind Kind;
            internal bool InputEnabled;

            internal Registration(string ownerId, RectTransform host, ExternalMapKind kind)
            {
                OwnerId = ownerId;
                Host = host;
                Kind = kind;
                MainController.ReadConfig();
                MiniController.ReadConfig();
            }
        }

        private readonly List<Registration> _registrations = new();
        private readonly Dictionary<string, Registration> _knownRegistrations = new(StringComparer.Ordinal);

        internal Registration Active
        {
            get
            {
                for (var i = _registrations.Count - 1; i >= 0; i--)
                {
                    if (_registrations[i].Host != null)
                    {
                        return _registrations[i];
                    }
                }
                return null;
            }
        }

        internal bool Register(string ownerId, RectTransform host, ExternalMapKind kind)
        {
            for (var i = 0; i < _registrations.Count; i++)
            {
                var registration = _registrations[i];
                if (registration.OwnerId != ownerId)
                {
                    continue;
                }
                if (registration.Host == host && registration.Kind == kind)
                {
                    return false;
                }

                _registrations.RemoveAt(i);
                registration.Host = host;
                registration.Kind = kind;
                registration.InputEnabled = false;
                _registrations.Add(registration);
                return true;
            }

            if (!_knownRegistrations.TryGetValue(ownerId, out var retained))
            {
                retained = new Registration(ownerId, host, kind);
                _knownRegistrations.Add(ownerId, retained);
            }
            retained.Host = host;
            retained.Kind = kind;
            retained.InputEnabled = false;
            _registrations.Add(retained);
            return true;
        }

        internal bool Unregister(string ownerId)
        {
            for (var i = 0; i < _registrations.Count; i++)
            {
                if (_registrations[i].OwnerId != ownerId)
                {
                    continue;
                }
                var registration = _registrations[i];
                _registrations.RemoveAt(i);
                registration.Host = null;
                return true;
            }
            return false;
        }

        internal Registration Get(string ownerId)
        {
            foreach (var registration in _registrations)
            {
                if (registration.OwnerId == ownerId)
                {
                    return registration;
                }
            }
            return null;
        }

        internal bool RemoveDestroyedHosts()
        {
            var removed = false;
            for (var i = _registrations.Count - 1; i >= 0; i--)
            {
                if (_registrations[i].Host != null)
                {
                    continue;
                }
                _registrations.RemoveAt(i);
                removed = true;
            }
            return removed;
        }

        internal void ReadConfig()
        {
            foreach (var registration in _knownRegistrations.Values)
            {
                registration.MainController.ReadConfig();
                registration.MiniController.ReadConfig();
            }
        }

        internal void Invalidate(MapDef definition)
        {
            foreach (var registration in _knownRegistrations.Values)
            {
                registration.MainController.Invalidate(definition);
                registration.MiniController.Invalidate(definition);
            }
        }

        internal void Clear()
        {
            _registrations.Clear();
            _knownRegistrations.Clear();
        }
    }
}
