using System.CommandLine;
using proxyProject.Interfaces;

namespace proxyProject;

public class CommandSetter : ICommandSetter
{
    private readonly RootCommand _rootCommand;

    public CommandSetter(RootCommand rootCommand)
    {
        _rootCommand = rootCommand;
    }

    public Option<T> CreateOption<T>(string shortcut, string description, ArgumentArity arity)
    {
        return new Option<T>(shortcut)
        {
            Description = description,
            Arity = arity
        };
    }

    public void SetCommand<T>(string shortcut, string description, ArgumentArity arity)
    {
        var option = CreateOption<T>(shortcut, description, ArgumentArity.ExactlyOne);
        _rootCommand.Add(option);
    }

    public void SetCommand<T>(string shortcut, string description, ArgumentArity arity, T defaultValue)
    {
        var option = CreateOption<T>(shortcut, description, ArgumentArity.ExactlyOne);
        option.DefaultValueFactory = _ => defaultValue;
        _rootCommand.Add(option);
    }
}