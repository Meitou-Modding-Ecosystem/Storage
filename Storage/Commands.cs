using Meitou.Simulation;
using Meitou.Simulation.Items;
using Storage.Filters;
using Storage.Network;

namespace Storage;

/// <summary>
/// Sets (or, with null, clears) a filter level of a storehouse's storage filters.
/// </summary>
public sealed record SetFilterCommand(string Storehouse, FilterScope Scope, string Key, StoragePriority? Level) : SimCommand;

/// <summary>
/// Puts a node in or out of a storehouse's hauling network.
/// </summary>
public sealed record SetNodeActiveCommand(string Storehouse, string Node, bool Active) : SimCommand;

/// <summary>
/// Sets how a node of a storehouse's network shares what it sends.
/// </summary>
public sealed record SetSplitCommand(string Storehouse, string Node, SplitMode Split) : SimCommand;

/// <summary>
/// Ticks or clears a node's Pick up loose items box: the storehouse's haulers bring loose items it takes to it.
/// </summary>
public sealed record SetPickUpCommand(string Storehouse, string Node, bool PickUp) : SimCommand;

/// <summary>
/// Places a node's card on a storehouse's network grid: <see cref="Card"/> 0 is the node's own, 1 and up its copies.
/// </summary>
public sealed record PlaceNodeCommand(string Storehouse, string Node, int Column, int Row, int Card = 0) : SimCommand;

/// <summary>
/// Adds a copy of a node's card to a storehouse's network grid at <see cref="Column"/>, <see cref="Row"/> (<see cref="Add"/>), or removes copy
/// <see cref="Card"/>.
/// </summary>
public sealed record CopyNodeCommand(string Storehouse, string Node, bool Add, int Column = 0, int Row = 0, int Card = 0) : SimCommand;

/// <summary>
/// Adds a link (and puts both ends in the network) or removes it; <see cref="Step"/> other than 0 moves it earlier or later among its source's
/// links instead; <see cref="Slot"/> 0 and up (with <see cref="Add"/>) sets the source's link of that number instead (an odd / even card's A, B...,
/// <see cref="HaulingNetwork.SetSlot"/>).
/// </summary>
public sealed record LinkCommand(string Storehouse, string From, string To, bool Add, int Step = 0, int Slot = -1) : SimCommand;

/// <summary>
/// Scans a storehouse's network now (the window's Rescan button).
/// </summary>
public sealed record RescanCommand(string Storehouse) : SimCommand;

/// <summary>
/// Gives the selected characters the hauler job at a storehouse.
/// </summary>
public sealed record AssignHaulersCommand(string Storehouse) : SimCommand;

/// <summary>
/// Sends a selected character to a storage of the network (the network inventory's Go there): a move order to it.
/// </summary>
public sealed record GoToStorageCommand(CharacterId Who, string Site) : SimCommand;
