using System.CommandLine;

namespace proxyProject.Tools.CommandSetter;

public class CommandSetter : ICommandSetter
{
    private readonly RootCommand _rootCommand;

    public CommandSetter(RootCommand rootCommand)
    {
        _rootCommand = rootCommand;
    }

    public Option<T> CreateOption<T>(string shortcut, string description, ArgumentArity arity, bool required = false)
    {
        return new Option<T>(shortcut)
        {
            Description = description,
            Arity = arity,
            Required = required
        };
    }

    public Option<T> SetCommand<T>(string shortcut, string description, ArgumentArity arity, bool required = false)
    {
        var option = CreateOption<T>(shortcut, description, arity, required);
        _rootCommand.Options.Add(option);
        return option;
    }

    public Option<T> SetCommand<T>(string shortcut, string description, ArgumentArity arity, T defaultValue, bool required = false)
    {
        var option = CreateOption<T>(shortcut, description, arity, required);
        option.DefaultValueFactory = _ => defaultValue;
        _rootCommand.Options.Add(option);
        return option;
    }
}