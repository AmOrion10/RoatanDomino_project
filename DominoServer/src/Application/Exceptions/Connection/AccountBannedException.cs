namespace Application.Exceptions.Connection;

public class AccountBannedException(string message) : BaseApplicationException(message)
{
}
