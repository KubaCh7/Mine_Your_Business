using System.Collections.Generic;
using UnityEngine;

namespace MineYourBusiness.Core
{
    // Przedmiot ze sklepu (piwo, bandaż, grzechotka). Implementuje Player, używają Economy i Core.
    // Metody Server... woła tylko host.
    public interface IGoods
    {
        int ItemId { get; }
        bool IsPaid { get; }          // nieopłaconego nie da się użyć
        bool IsCarried { get; }
        bool IsStored { get; }        // leży tam, gdzie odłożył go ServerPlace
        bool IsUsedUp { get; }        // wypite, rzucone albo rozbite; nie ma czego przechować
        ulong LastCarrierId { get; }  // kto ostatni niósł, albo Goods.Nobody
        void ServerSetup(int itemId, bool paid);              // po Instantiate, przed Spawn
        void ServerPlace(Vector3 surface, Quaternion rotation); // wyjmuje z rąk i kładzie na blacie
        void ServerPutBack();         // z powrotem na półkę, z której pochodzi
        void ServerMarkPaid();
        void ServerRemove();
    }

    public static class Goods
    {
        public const ulong Nobody = ulong.MaxValue;
        public const int Pickaxe = 7; // ItemId kilofa: po zapłaceniu idzie do slotu, zostawiony w kopalni przepada
    }

    // Implementuje Player: przedmioty schowane w kieszeni (bandaże), których nie widać w rękach.
    public interface IPockets
    {
        // Opróżnia kieszenie i dopisuje ItemId każdej sztuki. Działa też tuż po śmierci gracza.
        void ServerEmptyPockets(List<int> itemIds);
    }
}
