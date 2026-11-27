using Botlings.Model;
using Xunit;

namespace Botlings.Tests;

public class AgentOrderTests
{
    static AgentSnapshot A(string name, string host, int? number, bool remote = false) =>
        new($"{host}/{name}", name, host, AgentState.Done, null, DateTimeOffset.Now, false, remote, Number: number);

    [Fact]
    public void Every_machine_orders_heads_the_same_way()
    {
        AgentSnapshot[] onPc = [A("Botlings", "Desk", null), A("Rita", "Desk", 3), A("Ida", "Desk", 1), A("Delia", "Mac", 5, true), A("Hazel", "Mac", 4, true)];
        AgentSnapshot[] onMac = [.. onPc.Select(a => a with { Remote = !a.Remote })];

        string[] expected = ["Ida", "Rita", "Hazel", "Delia", "Botlings"];
        Assert.Equal(expected, onPc.Order(AgentOrder.Comparer).Select(a => a.Name));
        Assert.Equal(expected, onMac.Order(AgentOrder.Comparer).Select(a => a.Name));
    }

    [Fact]
    public void Two_heads_with_the_same_number_are_ordered_by_name()
    {
        AgentSnapshot[] botlings = [A("Rita", "Desk", 1), A("Ida", "Mac", 1)];

        Assert.Equal(["Ida", "Rita"], botlings.Order(AgentOrder.Comparer).Select(a => a.Name));
    }

    [Fact]
    public void Same_name_on_two_machines_is_ordered_by_host()
    {
        AgentSnapshot[] botlings = [A("Guest", "Mac", null), A("Guest", "Desk", null)];

        Assert.Equal(["Desk", "Mac"], botlings.Order(AgentOrder.Comparer).Select(a => a.Host));
    }
}
