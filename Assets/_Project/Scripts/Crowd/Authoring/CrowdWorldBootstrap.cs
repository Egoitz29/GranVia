using System;
using System.Collections.Generic;
using Unity.Entities;
using UnityEngine.Scripting;

namespace GranVia.Crowd
{
    /// <summary>
    /// Crea el mundo de Entities de siempre, pero sin los sistemas de Entities Graphics: a la multitud la dibuja
    /// <see cref="CrowdRenderer"/> y nadie más los usa. Sin nada que dibujar seguían trabajando en cada frame, y su dibujante
    /// hacía parar al hilo principal una vez más por cámara. El paquete se queda instalado: con él, Unity
    /// mete en el juego compilado las versiones de los shaders que dibujan muchas copias a la vez.
    /// </summary>
    [Preserve]
    public sealed class CrowdWorldBootstrap : ICustomBootstrap
    {
        private const string UnusedAssembly = "Unity.Entities.Graphics";

        public bool Initialize(string defaultWorldName)
        {
            var systems = new List<Type>();
            foreach (Type system in DefaultWorldInitialization.GetAllSystems(WorldSystemFilterFlags.Default))
            {
                if (system.Assembly.GetName().Name != UnusedAssembly)
                {
                    systems.Add(system);
                }
            }

            var world = new World(defaultWorldName, WorldFlags.Game);
            World.DefaultGameObjectInjectionWorld = world;
            DefaultWorldInitialization.AddSystemsToRootLevelSystemGroups(world, systems);
            ScriptBehaviourUpdateOrder.AppendWorldToCurrentPlayerLoop(world);
            return true;
        }
    }
}
