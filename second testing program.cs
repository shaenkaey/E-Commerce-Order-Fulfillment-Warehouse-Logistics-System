namespace OrderManagement;

internal sealed record Order(string Id, string Customer, string Contact, string Address,
    string Sku, int Quantity, string Type, string Status);
internal sealed record StatusChange(string Id, string Before, string After);

internal static class Program
{
    private static readonly CustomSet<string> products = new();
    private static readonly CustomSet<string> warehouseA = new(), warehouseB = new();
    private static readonly CustomMap<string, Order> orders = new();
    private static readonly CustomQueue<string> orderIds = new();
    private static readonly CustomQueue<string> packaging = new();
    private static readonly CustomPriorityQueue<string> dispatch = new();
    private static readonly CustomStack<StatusChange> history = new();
    private static int nextId = 1;

    private static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--self-test") { SelfTests.Run(); return; }
        Console.WriteLine("E-COMMERCE ORDER MANAGEMENT\nSession only: data disappears when you exit.");
        try
        {
            while (true)
            {
                Console.WriteLine("\n================================================");
                Console.WriteLine("[1] Register / Manage Products\n[2] Create Order\n[3] View All Orders\n[4] Start Packing Next Order\n[5] Mark Order as Packed\n[6] Dispatch Next Order\n[7] Mark Order as Delivered\n[8] Undo Last Status Update\n[9] Search Order\n[0] Exit");
                Console.WriteLine("FLOW: Pending -> Packing -> Packed -> Shipped -> Delivered");
                switch (Read("Choice: "))
                {
                    case "1": Products(); break;
                    case "2": AddOrder(); break;
                    case "3": View(); break;
                    case "4": StartPacking(); break;
                    case "5": Mark("Packing", "Packed"); break;
                    case "6": Dispatch(); break;
                    case "7": Mark("Shipped", "Delivered"); break;
                    case "8": Undo(); break;
                    case "9": Show(Find()); break;
                    case "0": return;
                    default: Console.WriteLine("Choose a listed option."); break;
                }
                Console.WriteLine("\nPress Enter to return to the main menu...");
                if (Console.ReadLine() is null) return;
            }
        }
        catch (EndOfStreamException) { Console.WriteLine("\nInput closed. Goodbye."); }
    }
    private static string Read(string prompt)
    {
        while (true)
        {
            Console.Write(prompt);
            string text = Console.ReadLine() ?? throw new EndOfStreamException();
            if (!string.IsNullOrWhiteSpace(text)) return text.Trim();
            Console.WriteLine("Required field.");
        }
    }
    private static int PositiveInt(string prompt)
    {
        while (true)
        {
            if (int.TryParse(Read(prompt), out int value) && value > 0) return value;
            Console.WriteLine("Enter a positive whole number.");
        }
    }
    private static bool Confirm() => Read("Confirm (Y/N): ").Equals("Y", StringComparison.OrdinalIgnoreCase);
    private static void Products()
    {
        Console.WriteLine("1 Register SKU in warehouse A/B\n2 View registry\n3 Compare warehouses");
        switch (Read("Choice: "))
        {
            case "1":
                string location = Read("Warehouse (A/B): ").ToUpperInvariant();
                if (location != "A" && location != "B") { Console.WriteLine("Invalid warehouse."); return; }
                string sku = Read("Product SKU: ").ToUpperInvariant();
                bool added = products.Add(sku);
                bool assigned = (location == "A" ? warehouseA : warehouseB).Add(sku);
                Console.WriteLine(added ? "New SKU registered." : "SKU already registered; no duplicate created.");
                Console.WriteLine(assigned ? "Added to warehouse." : "Already in this warehouse.");
                break;
            case "2": PrintSet("Product registry", products); break;
            case "3":
                PrintSet("Union: all SKUs in A or B", warehouseA.Union(warehouseB));
                PrintSet("Intersection: SKUs in both", warehouseA.Intersection(warehouseB));
                PrintSet("Difference: A only", warehouseA.Difference(warehouseB));
                PrintSet("Difference: B only", warehouseB.Difference(warehouseA)); break;
            default: Console.WriteLine("Invalid option."); break;
        }
    }
    private static void PrintSet(string label, CustomSet<string> set)
    { Console.WriteLine($"{label} ({set.Count}):"); set.Visit(Console.WriteLine); }
    private static void AddOrder()
    {
        if (products.Count == 0) { Console.WriteLine("No products yet. Use [1] to register a SKU first."); return; }
        PrintSet("Available SKUs", products);
        string sku = Read("Product SKU: ").ToUpperInvariant();
        if (!products.Contains(sku)) { Console.WriteLine("Unknown SKU. Register it using [1]."); return; }
        string customer = Read("Customer: "), contact = Read("Contact: "), address = Read("Shipping address: ");
        int quantity = PositiveInt("Quantity: ");
        string choice = Read("Type (1 Regular, 2 Express, 3 VIP): ");
        if (choice != "1" && choice != "2" && choice != "3") { Console.WriteLine("Invalid type; order not created."); return; }
        string type = choice == "1" ? "Regular" : choice == "2" ? "Express" : "VIP";
        string id = $"ORD-{nextId++:D3}";
        var order = new Order(id, customer, contact, address, sku, quantity, type, "Pending");
        orders.Put(id, order); orderIds.Enqueue(id);
        if (type == "Regular") packaging.Enqueue(id);
        Show(order);
        Console.WriteLine("NEXT: [4] Start Packing Next Order. All orders are visible in [3].");
    }
    private static Order? Find()
    {
        string id = Read("Order ID (0 to cancel): ").ToUpperInvariant();
        if (id == "0") return null;
        if (orders.TryGetValue(id, out var order)) return order;
        Console.WriteLine("Order not found. Use [3] to see Order IDs."); return null;
    }
    private static void Show(Order? order)
    {
        if (order is null) return;
        Console.WriteLine($"\n{order.Id} | {order.Type} | {order.Status}\nCustomer: {order.Customer}\nContact: {order.Contact}\nShip to: {order.Address}\nSKU: {order.Sku} | Quantity: {order.Quantity}");
    }
    private static void View(string? status = null)
    {
        Console.WriteLine($"\n--- {(status is null ? "ALL ORDERS" : status.ToUpperInvariant() + " ORDERS")} ---");
        Console.WriteLine("ORDER ID | TYPE | STATUS | CUSTOMER");
        int count = 0;
        orderIds.Visit(id =>
        {
            if (orders.TryGetValue(id, out var o) && (status is null || o.Status == status))
            { Console.WriteLine($"{id} | {o.Type} | {o.Status} | {o.Customer}"); count++; }
        });
        if (count == 0) Console.WriteLine("No orders found.");
    }
    private static void Change(Order order, string status)
    {
        history.Push(new StatusChange(order.Id, order.Status, status));
        ApplyStatus(order, status);
        Console.WriteLine($"{order.Id}: {order.Status} -> {status}");
    }
    // Keep dispatch tickets consistent when changing or undoing statuses.
    private static void ApplyStatus(Order order, string status)
    {
        if (order.Type != "Regular") dispatch.RemoveWhere(id => id == order.Id);
        orders.Put(order.Id, order with { Status = status });
        if (status == "Packed" && order.Type != "Regular")
            dispatch.Enqueue(order.Id, order.Type == "VIP" ? 2 : 1);
    }
    private static void StartPacking()
    {
        Console.WriteLine("1 Regular line (FIFO)\n2 Express/VIP line (arrival order; VIP priority applies at dispatch)\n0 Cancel");
        string line = Read("Choose packing line: ");
        if (line == "0") return;
        Order? next = null;
        if (line == "1")
        {
            // Peek through Visit first so cancelling does not remove the ticket.
            packaging.Visit(id =>
            {
                if (next is null && orders.TryGetValue(id, out var o) && o.Status == "Pending") next = o;
            });
        }
        else if (line == "2")
        {
            orderIds.Visit(id =>
            {
                if (next is null && orders.TryGetValue(id, out var o) && o.Status == "Pending" && o.Type != "Regular") next = o;
            });
        }
        else { Console.WriteLine("Invalid line."); return; }
        if (next is null) { Console.WriteLine("No pending orders in this line."); return; }
        Show(next);
        Console.WriteLine("Start packing this order?");
        if (!Confirm()) return;
        if (line == "1")
        {
            while (packaging.Count > 0)
                if (packaging.Dequeue() == next.Id) break;
        }
        Change(next, "Packing");
        Console.WriteLine("NEXT: [5] Mark Order as Packed when packing is finished.");
    }
    private static void Mark(string required, string next)
    {
        View(required);
        var order = Find(); if (order is null) return;
        if (order.Status != required)
        { Console.WriteLine($"Cannot change: this order is {order.Status}. Required status: {required}."); return; }
        Console.WriteLine($"{order.Id}: {required} -> {next}");
        if (!Confirm()) return;
        Change(order, next);
        if (next == "Packed") Console.WriteLine("NEXT: [6] Dispatch Next Order.");
    }
    private static void Dispatch()
    {
        Order? next = null;
        // Priority queue provides VIP before Express; ties follow packing completion order.
        dispatch.Visit(id =>
        {
            if (next is null && orders.TryGetValue(id, out var o) && o.Status == "Packed") next = o;
        });
        if (next is null)
        {
            // Regular dispatch is a creation-order scan of packed regular orders.
            orderIds.Visit(id =>
            {
                if (next is null && orders.TryGetValue(id, out var o) && o.Status == "Packed" && o.Type == "Regular") next = o;
            });
        }
        if (next is null) { Console.WriteLine("No packed orders. Finish packing using [5] first."); return; }
        Show(next);
        Console.WriteLine("Dispatch order? Ready VIP first, then Express, then Regular.");
        if (!Confirm()) return;
        if (next.Type != "Regular")
        {
            while (dispatch.Count > 0)
                if (dispatch.Dequeue() == next.Id) break;
        }
        Change(next, "Shipped");
        Console.WriteLine("NEXT: [7] Mark Order as Delivered after the customer receives it.");
    }
    private static void Undo()
    {
        if (history.Count == 0) { Console.WriteLine("Nothing to undo."); return; }
        var change = history.Peek();
        Console.WriteLine($"Undo {change.Id}: {change.After} -> {change.Before}");
        if (!Confirm()) return;
        if (!orders.TryGetValue(change.Id, out var order) || order.Status != change.After)
            throw new InvalidOperationException("History does not match current state.");
        history.Pop(); ApplyStatus(order, change.Before);
        if (change.Before == "Pending" && order.Type == "Regular") packaging.Enqueue(order.Id);
        Console.WriteLine("Status restored. Requeued regular orders go to the end; restored VIP/Express dispatch tickets go to the end of their priority group.");
        Console.WriteLine("Undo only reverses status changes, not product registrations or order creation.");
    }
}
