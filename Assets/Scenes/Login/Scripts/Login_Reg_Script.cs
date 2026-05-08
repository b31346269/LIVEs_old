using TMPro;
using UnityEngine;


public class Login_Reg_Script : MonoBehaviour
{
    [SerializeField]
    private TMP_InputField account_InputField;

    [SerializeField]
    private TMP_InputField password_InputField;

    public void OnLoginButtonClick()
    {        
        bool isVerifyUserCredentials = DatabaseManager.Instance.VerifyUserCredentials(account_InputField.text, password_InputField.text);
        
        if (!isVerifyUserCredentials)
        {
            Warning.Instance.ShowWarning("The account number or password is incorrect.");
        }
        else
        {
            GlobalVar.userName = account_InputField.text;
            Warning.Instance.ShowWarning("Login success.");
            account_InputField.text = "";
            password_InputField.text = "";
        }
    }

    public void OnRegisterButtonClick()
    {
        if (string.IsNullOrEmpty(account_InputField.text) || string.IsNullOrEmpty(password_InputField.text))
        {
            Warning.Instance.ShowWarning("The account or password cannot be empty.");
        }
        /*else if (password_InputField.text.Length < 6)
        {
            Warning.Instance.ShowWarning("The password must be at least 6 characters long.");
        }*/
        else
        {
            bool isSuccess = DatabaseManager.Instance.AddUser(account_InputField.text, password_InputField.text);

            if (isSuccess)
            {
                Warning.Instance.ShowWarning("Registration successful!");
            }
            else
            {
                Warning.Instance.ShowWarning("This user is already existed. \nPlease select another account name.");
            }
        }
        account_InputField.text = "";
        password_InputField.text = "";
    }
}
