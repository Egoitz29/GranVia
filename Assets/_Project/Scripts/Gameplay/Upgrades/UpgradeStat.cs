namespace GranVia.Gameplay.Upgrades
{
    /// <summary>
    /// Valores del jugador que pueden mejorar. El valor final de cada uno es su base (en
    /// <see cref="UpgradeCatalog"/>) con los efectos de todas las mejoras compradas aplicados.
    /// Añadir aquí un valor nuevo no rompe los assets: los enums se guardan por número, así que
    /// los nuevos van siempre al final.
    /// </summary>
    public enum UpgradeStat
    {
        /// <summary>Radio de la siega (m). 0 = solo muere el peatón al que apuntas.</summary>
        ScytheRadius = 0,

        /// <summary>Segundos de recarga entre siegas.</summary>
        ScytheCooldown = 1,

        /// <summary>Almas que da cada muerte.</summary>
        SoulsPerDeath = 2,

        // 3 era CritChance (crítico de la guadaña, quitado): no reutilizar el número.

        /// <summary>1 o más = se puede mantener pulsado para atacar sin hacer clic cada vez (ver <see cref="GranVia.Gameplay.Arsenal.HoldToAttack"/>).</summary>
        HoldToReap = 4,

        /// <summary>Marca de la muerte, el pacto de la magia: probabilidad (0..1) de que un muerto por la magia marque a cada vivo cercano. Los marcados no infectan.</summary>
        ContagionChance = 5,

        /// <summary>Distancia (m) a la que un muerto por la magia puede marcar.</summary>
        ContagionRadius = 6,

        /// <summary>Factor sobre el tiempo que tarda un marcado en caer (1 = el de la configuración).</summary>
        ContagionDelayScale = 7,

        // 8 era ContagionChain (cadenas de contagio, quitadas: un infectado no infecta): no reutilizar el número.

        /// <summary>Radio (m) del aura al caminar. 0 = sin aura.</summary>
        AuraRadius = 9,

        /// <summary>Segundos entre las muertes del aura.</summary>
        AuraInterval = 10,

        /// <summary>Segundos que siega la sombra lanzable. 0 = bloqueada.</summary>
        ShadowDuration = 11,

        /// <summary>Radio (m) de la sombra lanzable.</summary>
        ShadowRadius = 12,

        /// <summary>Recarga (s) de la sombra lanzable.</summary>
        ShadowCooldown = 13,

        // 14 era CritPower (crítico de la guadaña, quitado): no reutilizar el número.

        // 15 era ReapEcho (eco de la guadaña, quitado): no reutilizar el número.

        /// <summary>Segundos entre las muertes de la sombra lanzable.</summary>
        ShadowKillInterval = 16,

        /// <summary>Víctimas que se cobra el aura en cada pulso.</summary>
        AuraVictims = 17,

        /// <summary>Factor sobre la velocidad al andar y al correr (1 = normal).</summary>
        MoveSpeed = 18,

        /// <summary>1 o más = se tiene la pistola.</summary>
        Pistol = 19,

        /// <summary>1 o más = se tiene la metralleta.</summary>
        Smg = 20,

        /// <summary>Granadas que se pueden llevar. 0 = ninguna.</summary>
        Grenades = 21,

        /// <summary>Peatones que atraviesa cada bala además del primero.</summary>
        BulletPierce = 22,

        /// <summary>Factor sobre el tiempo de recarga de las armas de fuego (1 = normal).</summary>
        ReloadScale = 23,

        /// <summary>Radio (m) de la explosión de las granadas.</summary>
        BlastRadius = 24,

        /// <summary>Plomo maldito, el pacto a distancia: niveles. Con 1 o más, cada bala que acierta estalla y cada granada suelta otras.</summary>
        CursedRounds = 25,

        /// <summary>1 o más = se tiene el cuchillo de caza (tecla 6).</summary>
        Knife = 26,

        /// <summary>1 o más = se tiene la motosierra (tecla 5).</summary>
        Chainsaw = 27,

        /// <summary>1 o más = se tiene la minigun (tecla 7).</summary>
        Minigun = 28,

        /// <summary>1 o más = se tiene el lanzagranadas (tecla 8).</summary>
        Launcher = 29,

        /// <summary>1 o más = se tiene el imán de almas (tecla 4).</summary>
        SoulMagnet = 30,

        /// <summary>Niveles de la guadaña búmeran (tecla Q con ella en la mano): 0 = no se lanza; cada nivel llega más lejos y es más grande.</summary>
        ScytheBoomerang = 31,

        // 32 era FlockInterval (segundos entre cazas de la bandada; ahora manda FlockCrows): no reutilizar el número.

        // ---- Del árbol de cuatro ramas.

        /// <summary>
        /// Gente que muere con cada toque de la mano. 0 = como siempre: la mano comparte radio y recarga con la guadaña.
        /// Con 1 o más, la mano va por su cuenta (rama de magia) y la guadaña no la cambia.
        /// </summary>
        HandVictims = 33,

        /// <summary>1 o más = se tiene el báculo de plaga (tecla 4).</summary>
        PlagueStaff = 34,

        /// <summary>Factor sobre lo que tarda cada golpe de las armas cuerpo a cuerpo (1 = normal).</summary>
        MeleeTime = 35,

        /// <summary>Metros de más que alcanzan las armas cuerpo a cuerpo.</summary>
        MeleeReach = 36,

        /// <summary>Factor sobre el cargador de las armas a distancia (1 = normal).</summary>
        MagazineScale = 37,

        /// <summary>Factor sobre la espera de toda la magia: mano, charco, báculo y cuervos (1 = normal).</summary>
        MagicWait = 38,

        /// <summary>Niveles de más de la magia: víctimas de la mano, del báculo y de cada cuervo, y metros del charco.</summary>
        MagicPower = 39,

        /// <summary>Niveles de la oleada de cuervos (tecla X): 0 = no se lanza; cada nivel llega más lejos y es más ancha.</summary>
        FlockCharge = 40,

        /// <summary>Niveles del hálito helado (tecla C): 0 = sin él; cada nivel se lleva a más gente.</summary>
        ColdBreath = 41,

        /// <summary>Niveles de la danza macabra (tecla V): 0 = sin ella; cada nivel es más ancha.</summary>
        DanseMacabre = 42,

        /// <summary>Niveles de la hora final (tecla Z): 0 = sin ella; cada nivel llega más lejos.</summary>
        FinalHour = 43,

        // 44 era SpectralEdge (Filo espectral, quitada: la motosierra ya corta de serie a todos los que alcanza): no reutilizar el número.

        /// <summary>Cuervos de la Bandada de la Muerte. 0 = sin bandada. Cada uno caza al mismo ritmo: con el doble, el doble de cazas.</summary>
        FlockCrows = 45,

        /// <summary>1 o más = la pistola abre la nube del Chaparrón (<see cref="GranVia.Gameplay.PrestigeSkill.Downpour"/>). Solo si se eligió al pasar de mapa.</summary>
        Downpour = 46,

        /// <summary>1 o más = cada puñalada lanza las siete sombras (<see cref="GranVia.Gameplay.PrestigeSkill.Daggers"/>). Solo si se eligió al pasar de mapa.</summary>
        SevenShadows = 47,

        /// <summary>La ficha de El coro, de la metralleta (<see cref="GranVia.Gameplay.PrestigeSkill.Choir"/>).</summary>
        Choir = 48,

        /// <summary>La ficha de Los que vuelven, del báculo (<see cref="GranVia.Gameplay.PrestigeSkill.Risen"/>).</summary>
        Risen = 49,

        /// <summary>La ficha de La séptima trompeta, los agujeros negros del lanzagranadas (<see cref="GranVia.Gameplay.PrestigeSkill.Trumpet"/>).</summary>
        Trumpet = 50,

        /// <summary>La ficha de De tal palo, las astillas de la motosierra (<see cref="GranVia.Gameplay.PrestigeSkill.Splinter"/>).</summary>
        Splinter = 51,

        /// <summary>La ficha de Luna llena, la onda de la guadaña (<see cref="GranVia.Gameplay.PrestigeSkill.FullMoon"/>).</summary>
        FullMoon = 52,

        /// <summary>La ficha de Amén, el láser de la minigun (<see cref="GranVia.Gameplay.PrestigeSkill.Amen"/>).</summary>
        Amen = 53,
    }

    /// <summary>Cómo cambia una mejora el valor al que afecta.</summary>
    public enum UpgradeEffectMode
    {
        /// <summary>
        /// Suma: el primer nivel suma <c>firstLevelValue</c> y cada nivel más suma <c>perLevelValue</c>.
        /// </summary>
        Add = 0,

        /// <summary>
        /// Multiplica por <c>firstLevelValue</c> elevado al nivel (p. ej. 0,9 = un 10 % menos por nivel).
        /// Se aplica después de todas las sumas.
        /// </summary>
        Multiply = 1,
    }
}
