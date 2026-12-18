using qua3osu;

ConvertCommand command = new();
ConvertAction action = new(command);
command.SetAction(action.Convert);
return command.Parse(args).Invoke();
