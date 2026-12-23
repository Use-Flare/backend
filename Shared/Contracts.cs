public record Letter(Guid Id, string To, string Subject, string Link);
public record Viewer(Guid Id, string Email, string Role, bool Blocked);
