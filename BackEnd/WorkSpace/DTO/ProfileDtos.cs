namespace WorkSpace.DTO;

public record UpdateProfileRequest(string FullName, string UiLanguage, string SpokenLanguage);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword);
