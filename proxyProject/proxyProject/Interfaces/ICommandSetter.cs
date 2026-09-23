using System.CommandLine;

namespace proxyProject.Interfaces;

public interface ICommandSetter
{
    Option<T> CreateOption<T>(string shortcut, string description, ArgumentArity arity);
    void SetCommand<T>(string shortcut, string description, ArgumentArity arity);
    void SetCommand<T>(string shortcut, string description, ArgumentArity arity, T defaultValue);
}