using System.CommandLine;

namespace proxyProject.Tools.CommandSetter;

public interface ICommandSetter
{
    Option<T> CreateOption<T>(string shortcut, string description, ArgumentArity arity, bool required = false);
    Option<T> SetCommand<T>(string shortcut, string description, ArgumentArity arity, bool required = false);
    Option<T> SetCommand<T>(string shortcut, string description, ArgumentArity arity, T defaultValue, bool required = false);
}