namespace Application.Exceptions.Connection;

public class GuestActionNotAllowedException(string message) : BaseApplicationException(message);
